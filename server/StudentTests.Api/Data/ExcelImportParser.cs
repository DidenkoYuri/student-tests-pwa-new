using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace StudentTests.Api.Data;

public sealed record ExcelQuestion(string Type, string Text, string? Hint, string[] Options, int[] CorrectAnswers, string[] AcceptedTextAnswers, string Explanation, string? Image);
public sealed record ExcelFace(string Id, string Image);
public sealed record ExcelPlate(string Id, string Value);
public sealed record ExcelImportData(string? TopicId, string TopicTitle, string? TopicDescription, int? SortOrder, List<ExcelQuestion> Questions, List<ExcelFace>? Faces, List<ExcelPlate>? Plates);
public sealed record ExcelMemoryImportData(List<ExcelFace> Faces, List<ExcelPlate> Plates);

public static class ExcelImportParser
{
    private static readonly XNamespace MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static ExcelImportData Parse(Stream file)
    {
        using var workbook = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        if (workbook.Entries.Sum(entry => entry.Length) > 50_000_000) throw new InvalidDataException("Суммарный размер данных в Excel-книге слишком велик.");
        var sheets = ReadWorkbook(workbook);

        var questionsSheet = FindSheet(sheets, "Вопросы", "Questions");
        var questionRows = ReadTable(questionsSheet, "Вопросы");
        var parsedQuestions = new List<ExcelQuestion>();
        string? topicId = null, topicTitle = null, topicDescription = null;
        int? sortOrder = null;
        foreach (var (rowNumber, row) in questionRows)
        {
            string Value(params string[] names) => Get(row, questionsSheet.Headers, names);
            var rowTopicId = Value("Тема ID", "ID темы", "Код темы");
            var rowTopicTitle = Value("Название теста", "Тема", "Название темы");
            if (topicId is null)
            {
                topicId = rowTopicId;
                topicTitle = rowTopicTitle;
                topicDescription = questionsSheet.Headers.ContainsKey(Normalize("Описание темы")) ||
                                   questionsSheet.Headers.ContainsKey(Normalize("Описание теста")) ||
                                   questionsSheet.Headers.ContainsKey(Normalize("Описание"))
                    ? Value("Описание темы", "Описание теста", "Описание") : null;
                var orderText = Value("Порядок теста", "Порядок темы");
                if (!string.IsNullOrWhiteSpace(orderText))
                {
                    if (!int.TryParse(orderText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSortOrder))
                        throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: «Порядок теста» должен быть целым числом.");
                    sortOrder = parsedSortOrder;
                }
            }
            if (!string.IsNullOrWhiteSpace(rowTopicId) && !string.Equals(rowTopicId, topicId, StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(rowTopicTitle) && !string.Equals(rowTopicTitle, topicTitle, StringComparison.Ordinal))
                throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: в одной книге должна быть одна тема.");

            var text = Value("Вопрос", "Текст вопроса");
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: заполните «Вопрос».");
            var typeLabel = Normalize(Value("Тип", "Тип вопроса"));
            var type = typeLabel switch
            {
                "один" or "одинответ" or "single" => "single",
                "несколько" or "несколькоответов" or "multiple" or "multi" => "multi",
                "текст" or "вводтекста" or "text" => "text",
                "изображение" or "сизображением" or "image" => "image",
                "данет" or "да/нет" or "boolean" => "boolean",
                "соответствие" or "matching" => "matching",
                "порядок" or "order" => "order",
                "пропуски" or "gaps" => "gaps",
                "число" or "числовойответ" or "number" => "number",
                "развернутыйответ" or "essay" => "essay",
                _ => throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: неизвестный тип «{Value("Тип", "Тип вопроса")}». См. лист «Инструкция».")
            };

            var optionColumns = new[] { "A", "B", "C", "D", "E" };
            var options = new List<string>();
            var optionIndexes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var label in optionColumns)
            {
                var cyrillic = "АБВГД"[Array.IndexOf(optionColumns, label)].ToString();
                var value = Value($"Вариант {cyrillic}", $"Ответ {cyrillic}", cyrillic, $"Вариант {label}", $"Ответ {label}", label);
                if (string.IsNullOrWhiteSpace(value)) continue;
                optionIndexes[label] = options.Count;
                options.Add(value.Trim());
            }
            var correctText = Value("Правильные варианты", "Правильный ответ", "Ответы");
            var correctLabels = Split(correctText).Select(NormalizeOptionLabel).ToList();
            int[] correctAnswers;
            string[] accepted;
            if (type is "text" or "gaps" or "number")
            {
                accepted = SplitSemicolons(Value("Допустимые ответы", "Текстовые ответы", "Правильные варианты", "Правильный ответ"));
                if (accepted.Length == 0) throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: задайте правильный ответ в колонке «Правильные варианты».");
                correctAnswers = [];
                options.Clear();
                if (type == "gaps" && Regex.Matches(text, "___").Count != accepted.Length)
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: число пропусков ___ должно совпадать с числом ответов.");
                if (type == "number" && (accepted.Length > 2 || !double.TryParse(accepted[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) ||
                    (accepted.Length == 2 && (!double.TryParse(accepted[1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var tolerance) || !double.IsFinite(tolerance) || tolerance < 0))))
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: укажите число и необязательную неотрицательную погрешность.");
            }
            else if (type == "essay")
            {
                options.Clear();
                correctAnswers = [];
                accepted = [];
            }
            else if (type == "boolean")
            {
                options = ["Да", "Нет"];
                var answer = correctText.Trim().ToLowerInvariant();
                correctAnswers = answer switch
                {
                    "a" or "а" or "да" => [0],
                    "b" or "б" or "нет" => [1],
                    _ => throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: для «да/нет» укажите А (да) или Б (нет).")
                };
                accepted = [];
            }
            else if (type is "matching" or "order")
            {
                if (options.Count < 2 || (type == "matching" && options.Any(x => !MatchingPairs.TryNormalize(x, out _))))
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: заполните минимум два варианта; разделяйте термин и определение знаком |, / или \\.");
                if (type == "matching") options = options.Select(MatchingPairs.Normalize).ToList();
                correctAnswers = Enumerable.Range(0, options.Count).ToArray();
                accepted = [];
            }
            else
            {
                accepted = [];
                if (options.Count < 2) throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: заполните минимум два варианта ответа.");
                if (correctLabels.Count == 0 || correctLabels.Any(label => !optionIndexes.ContainsKey(label)))
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: в «Правильные варианты» укажите буквы А–Д, например А; В.");
                if (type is "single" or "image" && correctLabels.Count != 1)
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: для типа «один» укажите ровно одну букву.");
                if (correctLabels.Distinct(StringComparer.OrdinalIgnoreCase).Count() != correctLabels.Count)
                    throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: буквы правильных вариантов повторяются.");
                correctAnswers = correctLabels.Select(label => optionIndexes[label]).ToArray();
            }
            var imageName = Value("Изображение", "Файл изображения");
            var image = string.IsNullOrWhiteSpace(imageName) ? null : NormalizeImagePath(imageName);
            if (type == "image" && image is null)
                throw new InvalidDataException($"Лист «Вопросы», строка {rowNumber}: укажите файл в колонке «Изображение».");
            parsedQuestions.Add(new ExcelQuestion(type, text.Trim(), EmptyToNull(Value("Подсказка")), options.ToArray(), correctAnswers, accepted,
                Value("Пояснение", "Объяснение").Trim(), image));
            if (parsedQuestions.Count > 500) throw new InvalidDataException("В книге допускается не более 500 вопросов.");
        }

        if (!string.IsNullOrWhiteSpace(topicId) && !Regex.IsMatch(topicId, "^[a-z0-9-]{1,40}$"))
            throw new InvalidDataException("«Тема ID» может содержать латинские буквы в нижнем регистре, цифры и дефис (например, civil-law).");
        if (string.IsNullOrWhiteSpace(topicTitle)) throw new InvalidDataException("Заполните «Тема».");

        return new ExcelImportData(topicId, topicTitle, topicDescription, sortOrder, parsedQuestions, null, null);
    }

    public static ExcelMemoryImportData ParseMemory(Stream file)
    {
        using var workbook = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        if (workbook.Entries.Sum(entry => entry.Length) > 50_000_000) throw new InvalidDataException("Суммарный размер данных в Excel-книге слишком велик.");
        var memorySheet = FindOptionalSheet(ReadWorkbook(workbook), "Память", "Memory")
            ?? throw new InvalidDataException("В книге нужен лист «Память».");
        return ParseMemorySheet(memorySheet);
    }

    private static ExcelMemoryImportData ParseMemorySheet(SheetTable memorySheet)
    {
        var memoryRows = ReadTable(memorySheet, "Память");
        var faces = new List<ExcelFace>();
        var plates = new List<ExcelPlate>();
        foreach (var (rowNumber, row) in memoryRows)
        {
            string Value(params string[] names) => Get(row, memorySheet.Headers, names);
            var kind = Normalize(Value("Тип", "Вид"));
            var id = Value("Идентификатор", "ID").Trim();
            if (kind is "лицо" or "лицо(фото)" or "face")
            {
                var image = Value("Файл", "Изображение").Trim();
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(image)) throw new InvalidDataException($"Лист «Память», строка {rowNumber}: для лица заполните идентификатор и файл.");
                faces.Add(new ExcelFace(id, NormalizeImagePath(image)));
            }
            else if (kind is "номер" or "автомобильный номер" or "plate")
            {
                var value = Value("Номер", "Значение").Trim();
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(value)) throw new InvalidDataException($"Лист «Память», строка {rowNumber}: для номера заполните идентификатор и значение.");
                plates.Add(new ExcelPlate(id, value));
            }
            else throw new InvalidDataException($"Лист «Память», строка {rowNumber}: в типе укажите «лицо» или «номер».");
        }
        if (faces.Count < 20 || plates.Count < 20) throw new InvalidDataException("Лист «Память»: добавьте минимум 20 лиц и 20 автомобильных номеров.");
        if (faces.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != faces.Count || plates.Select(x => x.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != plates.Count)
            throw new InvalidDataException("Лист «Память»: идентификаторы должны быть уникальными.");
        return new ExcelMemoryImportData(faces, plates);
    }

    private static Dictionary<string, Dictionary<int, Dictionary<int, string>>> ReadWorkbook(ZipArchive workbook)
    {
        var workbookDoc = LoadXml(workbook, "xl/workbook.xml");
        var relationDoc = LoadXml(workbook, "xl/_rels/workbook.xml.rels");
        var relationTargets = relationDoc.Root!.Elements().ToDictionary(
            x => (string)x.Attribute("Id")!, x => (string)x.Attribute("Target")!);
        var shared = workbook.GetEntry("xl/sharedStrings.xml") is { } sharedEntry ? ReadSharedStrings(sharedEntry) : [];
        var sheets = new Dictionary<string, Dictionary<int, Dictionary<int, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in workbookDoc.Root!.Element(MainNs + "sheets")!.Elements(MainNs + "sheet"))
        {
            var name = (string?)sheet.Attribute("name") ?? "";
            var relId = (string?)sheet.Attribute(RelNs + "id") ?? throw new InvalidDataException("Не удалось определить связь листа Excel.");
            if (!relationTargets.TryGetValue(relId, out var target)) throw new InvalidDataException("В книге отсутствует лист, указанный в связях.");
            var entryName = target.StartsWith('/') ? target.TrimStart('/') : "xl/" + target;
            entryName = entryName.Replace('\\', '/');
            if (!entryName.StartsWith("xl/worksheets/", StringComparison.Ordinal) || entryName.Contains("../", StringComparison.Ordinal))
                throw new InvalidDataException("Некорректный путь листа Excel.");
            var entry = workbook.GetEntry(entryName) ?? throw new InvalidDataException($"Не найден лист «{name}».");
            sheets[name] = ReadSheet(entry, shared);
        }
        return sheets;
    }

    public static string NormalizeImagePath(string path)
    {
        path = path.Trim().Replace('\\', '/');
        if (path.StartsWith("images/", StringComparison.OrdinalIgnoreCase)) path = path[7..];
        if (path.Contains('/') || path is "." or "..") throw new InvalidDataException($"Имя изображения должно быть файлом в папке images/: {path}");
        return "images/" + path;
    }

    private static XDocument LoadXml(ZipArchive zip, string name)
    {
        var entry = zip.GetEntry(name) ?? throw new InvalidDataException("Файл не является корректной книгой Excel (.xlsx).");
        using var stream = entry.Open(); return XDocument.Load(stream);
    }

    private static List<string> ReadSharedStrings(ZipArchiveEntry entry)
    {
        using var stream = entry.Open(); var doc = XDocument.Load(stream);
        return doc.Root!.Elements(MainNs + "si").Select(x => string.Concat(x.Descendants(MainNs + "t").Select(t => t.Value))).ToList();
    }

    private static Dictionary<int, Dictionary<int, string>> ReadSheet(ZipArchiveEntry entry, List<string> shared)
    {
        using var stream = entry.Open(); var doc = XDocument.Load(stream);
        var rows = new Dictionary<int, Dictionary<int, string>>();
        foreach (var row in doc.Descendants(MainNs + "row"))
        {
            var rowNumber = (int?)row.Attribute("r") ?? rows.Count + 1;
            var cells = new Dictionary<int, string>();
            foreach (var cell in row.Elements(MainNs + "c"))
            {
                var reference = (string?)cell.Attribute("r") ?? "";
                var column = ColumnNumber(reference);
                var type = (string?)cell.Attribute("t");
                var value = type switch
                {
                    "inlineStr" => string.Concat(cell.Descendants(MainNs + "t").Select(x => x.Value)),
                    "s" => int.TryParse(cell.Element(MainNs + "v")?.Value, out var index) && index >= 0 && index < shared.Count ? shared[index] : "",
                    "b" => cell.Element(MainNs + "v")?.Value == "1" ? "TRUE" : "FALSE",
                    _ => cell.Element(MainNs + "v")?.Value ?? ""
                };
                if (column > 0) cells[column] = value;
            }
            rows[rowNumber] = cells;
        }
        return rows;
    }

    private static SheetTable FindSheet(Dictionary<string, Dictionary<int, Dictionary<int, string>>> sheets, params string[] names) =>
        FindOptionalSheet(sheets, names) ?? throw new InvalidDataException("В книге нужен лист «Вопросы».");

    private static SheetTable? FindOptionalSheet(Dictionary<string, Dictionary<int, Dictionary<int, string>>> sheets, params string[] names)
    {
        foreach (var name in names)
        {
            var entry = sheets.FirstOrDefault(x => string.Equals(Normalize(x.Key), Normalize(name), StringComparison.Ordinal));
            if (!string.IsNullOrEmpty(entry.Key)) return new SheetTable(entry.Value);
        }
        return null;
    }

    private static List<(int RowNumber, Dictionary<int, string> Cells)> ReadTable(SheetTable sheet, string sheetName)
    {
        var headerRow = sheet.Rows.OrderBy(x => x.Key).FirstOrDefault();
        if (headerRow.Value is null) throw new InvalidDataException($"Лист «{sheetName}» пуст.");
        sheet.Headers = headerRow.Value.ToDictionary(x => Normalize(x.Value), x => x.Key);
        var result = new List<(int, Dictionary<int, string>)>();
        foreach (var row in sheet.Rows.Where(x => x.Key > headerRow.Key).OrderBy(x => x.Key))
        {
            if (row.Value.Values.All(string.IsNullOrWhiteSpace)) continue;
            result.Add((row.Key, row.Value));
        }
        if (result.Count == 0 && sheetName == "Вопросы") throw new InvalidDataException("Лист «Вопросы» не содержит строк с вопросами.");
        return result;
    }

    private static string Get(Dictionary<int, string> row, Dictionary<string, int> headers, params string[] names)
    {
        foreach (var name in names)
            if (headers.TryGetValue(Normalize(name), out var column) && row.TryGetValue(column, out var value)) return value.Trim();
        return "";
    }

    private static int ColumnNumber(string reference)
    {
        var result = 0;
        foreach (var c in reference)
        {
            if (!char.IsLetter(c)) break;
            result = result * 26 + char.ToUpperInvariant(c) - 'A' + 1;
        }
        return result;
    }

    private static string[] Split(string value) => value.Split([';', '|', '\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    private static string[] SplitSemicolons(string value) => value.Split([';', '|', '\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    private static string Normalize(string value) => value.Trim().ToLowerInvariant().Replace('ё', 'е').Replace(" ", "").Replace("_", "");
    private static string NormalizeOptionLabel(string value) => value.Trim().ToUpperInvariant() switch
    {
        "А" => "A", "Б" => "B", "В" => "C", "Г" => "D", "Д" => "E",
        "С" => "C", "Е" => "E", _ => value.Trim().ToUpperInvariant()
    };
    private static string? EmptyToNull(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed class SheetTable(Dictionary<int, Dictionary<int, string>> rows)
    {
        public Dictionary<int, Dictionary<int, string>> Rows { get; } = rows;
        public Dictionary<string, int> Headers { get; set; } = [];
    }
}
