"""Build the downloadable Excel authoring template using only Python's standard library."""
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile
import xml.etree.ElementTree as ET

OUT = Path(__file__).resolve().parents[1] / "public" / "excel-template.xlsx"
MAIN = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
REL = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
PKG = "http://schemas.openxmlformats.org/package/2006/relationships"
CT = "http://schemas.openxmlformats.org/package/2006/content-types"
ET.register_namespace("", MAIN)
ET.register_namespace("r", REL)


def col_name(number):
    result = ""
    while number:
        number, remainder = divmod(number - 1, 26)
        result = chr(65 + remainder) + result
    return result


def make_sheet(rows, widths, autofilter=None, validations=None):
    root = ET.Element(f"{{{MAIN}}}worksheet")
    views = ET.SubElement(root, f"{{{MAIN}}}sheetViews")
    view = ET.SubElement(views, f"{{{MAIN}}}sheetView", workbookViewId="0")
    ET.SubElement(view, f"{{{MAIN}}}pane", ySplit="1", topLeftCell="A2", activePane="bottomLeft", state="frozen")
    cols = ET.SubElement(root, f"{{{MAIN}}}cols")
    for index, width in enumerate(widths, 1):
        ET.SubElement(cols, f"{{{MAIN}}}col", min=str(index), max=str(index), width=str(width), customWidth="1")
    data = ET.SubElement(root, f"{{{MAIN}}}sheetData")
    for row_index, values in enumerate(rows, 1):
        row = ET.SubElement(data, f"{{{MAIN}}}row", r=str(row_index))
        for col_index, value in enumerate(values, 1):
            if value is None or value == "":
                continue
            cell = ET.SubElement(row, f"{{{MAIN}}}c", r=f"{col_name(col_index)}{row_index}", t="inlineStr")
            if row_index == 1:
                cell.set("s", "1")
            inline = ET.SubElement(cell, f"{{{MAIN}}}is")
            text = ET.SubElement(inline, f"{{{MAIN}}}t")
            if str(value).strip() != str(value):
                text.set("{http://www.w3.org/XML/1998/namespace}space", "preserve")
            text.text = str(value)
    if autofilter:
        ET.SubElement(root, f"{{{MAIN}}}autoFilter", ref=autofilter)
    if validations:
        container = ET.SubElement(root, f"{{{MAIN}}}dataValidations", count=str(len(validations)))
        for reference, choices in validations:
            validation = ET.SubElement(container, f"{{{MAIN}}}dataValidation", type="list", allowBlank="1", showErrorMessage="1", sqref=reference)
            formula = ET.SubElement(validation, f"{{{MAIN}}}formula1")
            formula.text = f'"{choices}"'
    ET.SubElement(root, f"{{{MAIN}}}pageMargins", left="0.7", right="0.7", top="0.75", bottom="0.75", header="0.3", footer="0.3")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


questions = [[
    "Название теста", "Порядок теста", "Тип вопроса", "Вопрос", "Подсказка",
    "Вариант А", "Вариант Б", "Вариант В", "Вариант Г", "Вариант Д",
    "Правильные варианты", "Допустимые ответы", "Пояснение", "Изображение",
], [
    "Пример теста", "1", "один", "Какой вариант правильный?", "Выберите один вариант",
    "Правильный вариант", "Неправильный вариант", "Ещё вариант",
    None, None, "А", None, "Здесь напишите пояснение.", None,
], [
    None, None, "несколько", "Выберите все правильные ответы", None,
    "Первый правильный", "Неправильный", "Второй правильный", None, None, "А; В", None,
    "Укажите пояснение.", None,
], [
    None, None, "текст", "Введите термин", None, None, None, None, None, None,
    "термин; допустимый ответ", None, "Для текста варианты ответа не нужны.", None,
], [
    None, None, "изображение", "Что показано на картинке?", None,
    "Книга", "Часы", "Календарь", None, None, "А", None, "Положите book.jpg в папку images/ архива.", "book.jpg",
], [
    None, None, "да/нет", "Верно ли утверждение?", None,
    None, None, None, None, None, "А", None, "А — да, Б — нет.", None,
], [
    None, None, "соответствие", "Сопоставьте термины и определения", None,
    "Термин 1 | Определение 1", "Термин 2 | Определение 2", None, None, None, None, None, None, None,
], [
    None, None, "порядок", "Расположите этапы по порядку", None,
    "Первый этап", "Второй этап", "Третий этап", None, None, None, None, None, None,
], [
    None, None, "пропуски", "Первый месяц года — ___", None,
    None, None, None, None, None, "январь", None, None,
], [
    None, None, "число", "Сколько будет 6 × 7?", None,
    None, None, None, None, None, "42; 0", None, None,
], [
    None, None, "развёрнутый ответ", "Объясните значение термина", None,
    None, None, None, None, None, None, "Ответ проверяет преподаватель.", None,
]]
questions = [row + [None] * (len(questions[0]) - len(row)) for row in questions]
questions = [row[:1] + row[2:] for row in questions]
questions = [row[:3] + row[4:] for row in questions]
questions = [row[:9] + row[10:] for row in questions]
questions = [row[:9] + row[10:] for row in questions]
memory = [["Тип", "Идентификатор", "Файл", "Номер"]]
instructions = [
    ["Инструкция к шаблону"],
    ["Лист «Вопросы»: одна строка — один вопрос. В первой строке укажите название теста; для следующих вопросов название можно не повторять."],
    ["При первой загрузке внутренний ID создаётся автоматически. Повторная загрузка теста с тем же названием обновляет его вопросы."],
    ["Порядок показа задаётся преподавателем в кабинете. При импорте он не меняется."],
    ["Тип выбирается из списка. Примеры всех типов находятся на листе «Вопросы». Замените примеры своими строками."],
    ["Один, несколько, изображение: заполните варианты А–Д и правильные буквы. Старые шаблоны с латинскими A–E тоже поддерживаются."],
    ["Да/нет: заполните название теста, тип вопроса, вопрос (утверждение) и «Правильные варианты». А означает «Да», Б — «Нет». Варианты А–Д оставьте пустыми, ответы создаются автоматически."],
    ["Соответствие: заполните название теста, тип вопроса, вопрос и минимум две пары в вариантах А–Д. Разделяйте термин и определение знаком |, / или \\ с пробелами или без. Например Неосторожность / Легкомыслие или небрежность. «Правильные варианты» оставьте пустыми."],
    ["Порядок: заполните название теста, тип вопроса, вопрос и варианты А–Д в правильной последовательности. Например А — Возбуждение уголовного дела, Б — Предварительное расследование, В — Судебное разбирательство. Г и Д необязательны. «Правильные варианты» оставьте пустыми. Программа перемешает элементы для студента."],
    ["Текст: заполните «Название теста», «Тип вопроса», «Вопрос» и «Правильные варианты». В «Правильные варианты» впишите сам ответ, например Прямой умысел. Варианты А–Д оставьте пустыми."],
    ["Для текста допустимые написания разделяйте через ;."],
    ["Пропуски: заполните название теста, тип вопроса, вопрос и правильные варианты. Каждый пропуск обозначьте тремя подчёркиваниями ___. Например, Вина выражается в форме ___ или ___. В «Правильных вариантах» укажите умысла; неосторожности."],
    ["Ответы идут по порядку, их число должно совпадать с числом пропусков. Варианты А–Д оставьте пустыми. Студент вводит слова в поля внутри предложения. Все пропуски должны быть верными, регистр не учитывается."],
    ["Число: заполните «Название теста», «Тип вопроса», «Вопрос» и «Правильные варианты». Варианты А–Д оставьте пустыми."],
    ["В «Правильные варианты» укажите число, например 42. Без погрешности требуется точное совпадение."],
    ["При необходимости укажите погрешность через точку с запятой. 42; 0,5 принимает ответы от 41,5 до 42,5 включительно. Пример для дробного числа — 42,0; 0,01."],
    ["Развёрнутый ответ: заполните название теста, тип вопроса и вопрос. Например, Объясните различие между прямым и косвенным умыслом."],
    ["Варианты А–Д, правильные варианты и изображение оставьте пустыми. Студент пишет ответ своими словами. Откройте «Результаты» → нужную попытку → «Разбор по вопросам». Нажмите «Зачесть» или «Не зачесть», затем обновите список результатов."],
    ["Пояснение к вопросу можно добавить в кабинете преподавателя при редактировании теста."],
    ["Правильные варианты — буквы А–Д через точку с запятой, например А; В. Для типа «один» укажите одну букву."],
    ["Изображение: заполните название теста, тип вопроса, вопрос, минимум два варианта А–Д, одну букву в «Правильные варианты» и имя файла в «Изображение», например scheme.png."],
    ["Для изображения положите файл в папку images/ рядом с tests.xlsx и упакуйте их в ZIP. Имя файла должно точно совпадать с указанным в Excel."],
    ["Лист «Память» необязательный: добавьте минимум 20 лиц и 20 номеров. Для лица заполните тип, ID, Файл; для номера — тип, ID, Номер."],
    ["Идентификатор — произвольный уникальный код, например face_001, face_002 или plate_001. Коды не должны повторяться на листе. ФИО не требуется."],
    ["В «Файл» укажите точное имя фотографии с расширением, например photo1.jpg."],
    ["На листе «Вопросы» список «Тип вопроса» и на листе «Память» список «Тип» доступны во всех строках под заголовками."],
    ["Упаковка: tests.xlsx и необязательная папка images/ должны лежать в корне ZIP-архива."],
    ["ZIP для тестов и наборов памяти может занимать до 100 МБ. После распаковки общий размер файлов ограничен 200 МБ."],
]

sheet_rows = [questions, memory, instructions]
sheet_names = ["Вопросы", "Память", "Инструкция"]
widths = [[28, 16, 40, 24, 24, 24, 24, 32, 38, 24], [18, 22, 32, 24], [110]]
validations = [[("B2:B1048576", "один,несколько,текст,изображение,да/нет,соответствие,порядок,пропуски,число,развёрнутый ответ")], [("A2:A1048576", "лицо,номер")], None]

content_types = ET.Element(f"{{{CT}}}Types")
ET.SubElement(content_types, f"{{{CT}}}Default", Extension="rels", ContentType="application/vnd.openxmlformats-package.relationships+xml")
ET.SubElement(content_types, f"{{{CT}}}Default", Extension="xml", ContentType="application/xml")
ET.SubElement(content_types, f"{{{CT}}}Override", PartName="/xl/workbook.xml", ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")
ET.SubElement(content_types, f"{{{CT}}}Override", PartName="/xl/styles.xml", ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")
for index in range(1, 4):
    ET.SubElement(content_types, f"{{{CT}}}Override", PartName=f"/xl/worksheets/sheet{index}.xml", ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")

root_rels = ET.Element(f"{{{PKG}}}Relationships")
ET.SubElement(root_rels, f"{{{PKG}}}Relationship", Id="rId1", Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", Target="xl/workbook.xml")
workbook = ET.Element(f"{{{MAIN}}}workbook")
sheets = ET.SubElement(workbook, f"{{{MAIN}}}sheets")
for index, name in enumerate(sheet_names, 1):
    ET.SubElement(sheets, f"{{{MAIN}}}sheet", {"name": name, "sheetId": str(index), f"{{{REL}}}id": f"rId{index}"})
book_rels = ET.Element(f"{{{PKG}}}Relationships")
for index in range(1, 4):
    ET.SubElement(book_rels, f"{{{PKG}}}Relationship", Id=f"rId{index}", Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", Target=f"worksheets/sheet{index}.xml")
ET.SubElement(book_rels, f"{{{PKG}}}Relationship", Id="rId4", Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", Target="styles.xml")

styles = ET.Element(f"{{{MAIN}}}styleSheet")
fonts = ET.SubElement(styles, f"{{{MAIN}}}fonts", count="2")
base_font = ET.SubElement(fonts, f"{{{MAIN}}}font")
ET.SubElement(base_font, f"{{{MAIN}}}sz", val="11")
ET.SubElement(base_font, f"{{{MAIN}}}name", val="Calibri")
ET.SubElement(fonts, f"{{{MAIN}}}font")
ET.SubElement(fonts[1], f"{{{MAIN}}}name", val="Calibri")
ET.SubElement(fonts[1], f"{{{MAIN}}}sz", val="11")
ET.SubElement(fonts[1], f"{{{MAIN}}}b")
ET.SubElement(fonts[1], f"{{{MAIN}}}color", rgb="FFFFFFFF")
fills = ET.SubElement(styles, f"{{{MAIN}}}fills", count="3")
fill_none = ET.SubElement(fills, f"{{{MAIN}}}fill")
ET.SubElement(fill_none, f"{{{MAIN}}}patternFill", patternType="none")
fill_gray = ET.SubElement(fills, f"{{{MAIN}}}fill")
ET.SubElement(fill_gray, f"{{{MAIN}}}patternFill", patternType="gray125")
solid = ET.SubElement(fills, f"{{{MAIN}}}fill")
pattern = ET.SubElement(solid, f"{{{MAIN}}}patternFill", patternType="solid")
ET.SubElement(pattern, f"{{{MAIN}}}fgColor", rgb="FF283C5F")
ET.SubElement(pattern, f"{{{MAIN}}}bgColor", indexed="64")
borders = ET.SubElement(styles, f"{{{MAIN}}}borders", count="1")
border = ET.SubElement(borders, f"{{{MAIN}}}border")
for side in ("left", "right", "top", "bottom", "diagonal"):
    ET.SubElement(border, f"{{{MAIN}}}{side}")
cell_style_xfs = ET.SubElement(styles, f"{{{MAIN}}}cellStyleXfs", count="1")
ET.SubElement(cell_style_xfs, f"{{{MAIN}}}xf", numFmtId="0", fontId="0", fillId="0", borderId="0")
cell_xfs = ET.SubElement(styles, f"{{{MAIN}}}cellXfs", count="2")
ET.SubElement(cell_xfs, f"{{{MAIN}}}xf", numFmtId="0", fontId="0", fillId="0", borderId="0", xfId="0")
header_xf = ET.SubElement(cell_xfs, f"{{{MAIN}}}xf", numFmtId="0", fontId="1", fillId="2", borderId="0", xfId="0", applyFont="1", applyFill="1", applyAlignment="1")
ET.SubElement(header_xf, f"{{{MAIN}}}alignment", horizontal="center", vertical="center", wrapText="1")
cell_styles = ET.SubElement(styles, f"{{{MAIN}}}cellStyles", count="1")
ET.SubElement(cell_styles, f"{{{MAIN}}}cellStyle", name="Normal", xfId="0", builtinId="0")

OUT.parent.mkdir(parents=True, exist_ok=True)
with ZipFile(OUT, "w", ZIP_DEFLATED) as book:
    book.writestr("[Content_Types].xml", ET.tostring(content_types, encoding="utf-8", xml_declaration=True))
    book.writestr("_rels/.rels", ET.tostring(root_rels, encoding="utf-8", xml_declaration=True))
    book.writestr("xl/workbook.xml", ET.tostring(workbook, encoding="utf-8", xml_declaration=True))
    book.writestr("xl/_rels/workbook.xml.rels", ET.tostring(book_rels, encoding="utf-8", xml_declaration=True))
    book.writestr("xl/styles.xml", ET.tostring(styles, encoding="utf-8", xml_declaration=True))
    for index, rows in enumerate(sheet_rows, 1):
        book.writestr(f"xl/worksheets/sheet{index}.xml", make_sheet(rows, widths[index - 1], f"A1:{col_name(len(rows[0]))}501" if index == 1 else None, validations[index - 1]))
print(OUT)
