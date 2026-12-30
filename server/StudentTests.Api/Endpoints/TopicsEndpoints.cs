using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Claims;
using StudentTests.Api.Data;
using StudentTests.Api.Models;
using Microsoft.OpenApi.Models;

internal static class TopicsEndpoints
{
    private const int ArchiveLimitMb = 100;
    private const int ArchiveLimitBytes = ArchiveLimitMb * 1_000_000;
    private const int WorkbookLimitBytes = 10_000_000;
    private const int UnpackedLimitMb = 200;
    private const int UnpackedLimitBytes = UnpackedLimitMb * 1_000_000;

    private static void SetImportBodyLimit(HttpRequest request, int limit)
    {
        var feature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = limit;
    }

    private static FileStream OpenImportBuffer() => new(
        Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024,
        FileOptions.Asynchronous | FileOptions.DeleteOnClose);

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Тесты");
        routes.MapGet("/api/topics", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var query = db.Topics.AsNoTracking().Where(x => x.IsActive);
            if (http.User.IsInRole("student"))
            {
                var student = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var ids = await db.Database.SqlQuery<string>($"""
                    SELECT DISTINCT a.topic_id AS "Value" FROM test_assignments a
                    JOIN "Users" u ON u."StudyGroupId"=a.group_id OR u."Id"=a.student_id
                    WHERE u."Id"={student} AND a.mode NOT IN ('memory','memory_faces','memory_plates')
                    AND (a.starts_at IS NULL OR a.starts_at <= now()) AND (a.ends_at IS NULL OR a.ends_at > now())
                    """).ToListAsync(ct);
                query = query.Where(x => ids.Contains(x.Id));
            }
            return Results.Ok(await query.OrderBy(x => x.SortOrder)
                .Select(x => new TopicDto(x.Id, x.Title, x.Description, x.Questions.Count, x.Instruction, x.BlockScreenCopy)).ToListAsync(ct));
        }).RequireAuthorization().WithSummary("Доступные темы").Produces<TopicDto[]>(200).Produces<ApiError>(500);

        routes.MapGet("/api/topics/{topicId}/questions", async (string topicId, int? count, AppDbContext db, CancellationToken ct) =>
        {
            if (!await db.Topics.AnyAsync(x => x.Id == topicId && x.IsActive, ct)) return Results.NotFound(new { code = "not_found", message = "Тема не найдена" });
            IQueryable<Question> query = db.Questions.AsNoTracking().Where(x => x.TopicId == topicId).OrderBy(x => x.SortOrder);
            if (count is <= 0) return Results.BadRequest(new { code = "invalid_count", message = "Количество вопросов должно быть больше нуля" });
            if (count.HasValue) query = query.Take(count.Value);
            var questions = await query.Select(x => new QuestionDto(
                x.Id, x.Type, x.Text, x.Hint, x.Options, x.CorrectAnswers, x.AcceptedTextAnswers, x.Explanation, x.ImageUrl)).ToListAsync(ct);
            return Results.Ok(questions);
        }).RequireAuthorization("Teacher").WithSummary("Вопросы темы для преподавателя").Produces<QuestionDto[]>(200).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/admin/topics", async (AppDbContext db, CancellationToken ct) =>
        {
            var topics = await db.Topics.AsNoTracking().Include(x => x.Questions).OrderBy(x => x.SortOrder).ThenBy(x => x.Title).ToListAsync(ct);
            return Results.Ok(topics.Select(x => new AdminTopicDto(x.Id, x.Title, x.Description, x.SortOrder, x.IsActive,
                x.Questions.OrderBy(q => q.SortOrder).Select(q => new AdminQuestionDto(q.Type, q.Text, q.Hint, q.Options, q.CorrectAnswers,
                    q.AcceptedTextAnswers, q.Explanation, q.ImageUrl)).ToList(), x.Instruction, x.BlockScreenCopy)));
        }).RequireAuthorization("Teacher").WithSummary("Каталог преподавателя").Produces<AdminTopicDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapPost("/api/admin/question-images", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || request.ContentLength is > 5_100_000)
                return Results.BadRequest(new { code = "invalid_request", message = "Передайте изображение до 5 МБ." });
            var file = (await request.ReadFormAsync(ct)).Files.GetFile("image");
            if (file is null || file.Length is < 12 or > 5_000_000)
                return Results.BadRequest(new { code = "invalid_request", message = "Выберите изображение до 5 МБ." });
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            await using var source = file.OpenReadStream();
            var signature = new byte[12];
            await source.ReadExactlyAsync(signature, ct);
            if (!QuestionImages.Matches(extension, signature))
                return Results.BadRequest(new { code = "invalid_request", message = "Поддерживаются JPG, PNG, WEBP и GIF." });
            var dir = Path.Combine(MemoryPoolStore.Root(env), "questions");
            Directory.CreateDirectory(dir);
            var name = Guid.NewGuid().ToString("N") + extension;
            await using (var target = File.Create(Path.Combine(dir, name)))
            {
                await target.WriteAsync(signature, ct);
                await source.CopyToAsync(target, ct);
            }
            return Results.Ok(new { imageUrl = "/uploads/questions/" + name });
        }).RequireAuthorization("Teacher").WithSummary("Загрузка иллюстрации").Produces<ImageInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(413).Produces<ApiError>(500);

        routes.MapPost("/api/admin/topics", async (UpdateTopicRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var error = ValidateNewTopic(request);
            if (error is not null) return Results.BadRequest(new { code = "invalid_request", message = error });
            if (request.Instruction?.Length > 5000) return Results.BadRequest(new { message = "Инструкция до 5000 символов." });
            var topicId = Guid.NewGuid().ToString("N");
            if (request.Questions!.Any(q => !QuestionImages.AllowedUrl(q.ImageUrl)))
                return Results.BadRequest(new { code = "invalid_request", message = "Загрузите изображение через редактор." });
            var topic = new Topic
            {
                Id = topicId, Title = request.Title.Trim(), Description = request.Description?.Trim() ?? "", Instruction = request.Instruction?.Trim(),
                BlockScreenCopy = request.BlockScreenCopy ?? true,
                SortOrder = request.SortOrder, IsActive = true,
                Questions = request.Questions!.Select((q, index) => new Question
                {
                    TopicId = topicId, SortOrder = index, Type = q.Type, Text = q.Text.Trim(),
                    Hint = string.IsNullOrWhiteSpace(q.Hint) ? null : q.Hint.Trim(),
                    Options = q.Options?.Select(x => q.Type == "matching" ? MatchingPairs.Normalize(x) : x.Trim()).ToArray() ?? [],
                    CorrectAnswers = q.CorrectAnswers ?? [],
                    AcceptedTextAnswers = q.AcceptedTextAnswers?.Select(x => x.Trim()).ToArray() ?? [],
                    Explanation = q.Explanation?.Trim() ?? "", ImageUrl = string.IsNullOrWhiteSpace(q.ImageUrl) ? null : q.ImageUrl
                }).ToList()
            };
            db.Topics.Add(topic);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/admin/topics/{topicId}", new { id = topicId, message = "Тест создан" });
        }).RequireAuthorization("Teacher").WithSummary("Создание темы").Produces<TopicCreatedInfo>(201).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapPut("/api/admin/topics/{topicId}", async (string topicId, UpdateTopicRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var topic = await db.Topics.Include(x => x.Questions).SingleOrDefaultAsync(x => x.Id == topicId, ct);
            if (topic is null) return Results.NotFound(new { code = "not_found", message = "Тест не найден" });
            if (request.Instruction?.Length > 5000) return Results.BadRequest(new { message = "Инструкция до 5000 символов." });
            if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 120 || (request.Description?.Length ?? 0) > 500 || request.Questions is null || request.Questions.Count is < 1 or > 500)
                return Results.BadRequest(new { code = "invalid_request", message = "Укажите название (до 120 символов), описание (до 500 символов) и от 1 до 500 вопросов." });

            for (var index = 0; index < request.Questions.Count; index++)
            {
                var q = request.Questions[index];
                var error = ValidateQuestion(q, index);
                if (error is not null) return Results.BadRequest(new { code = "invalid_request", message = error });
                if (!QuestionImages.AllowedUrl(q.ImageUrl) && (!q.ImageUrl!.StartsWith($"/uploads/{topicId}/", StringComparison.Ordinal) || q.ImageUrl.Contains("..", StringComparison.Ordinal)))
                    return Results.BadRequest(new { code = "invalid_request", message = $"Вопрос {index + 1}: изображение должно быть файлом этой темы, загруженным через Excel/ZIP." });
            }

            topic.Title = request.Title.Trim();
            topic.Description = request.Description?.Trim() ?? "";
            topic.Instruction = request.Instruction?.Trim();
            if (request.BlockScreenCopy.HasValue) topic.BlockScreenCopy = request.BlockScreenCopy.Value;
            topic.SortOrder = request.SortOrder;
            db.Questions.RemoveRange(topic.Questions);
            topic.Questions = request.Questions.Select((q, index) => new Question
            {
                TopicId = topicId, SortOrder = index, Type = q.Type, Text = q.Text.Trim(), Hint = string.IsNullOrWhiteSpace(q.Hint) ? null : q.Hint.Trim(),
                Options = q.Options?.Select(x => q.Type == "matching" ? MatchingPairs.Normalize(x) : x.Trim()).ToArray() ?? [], CorrectAnswers = q.CorrectAnswers ?? [],
                AcceptedTextAnswers = q.AcceptedTextAnswers?.Select(x => x.Trim()).ToArray() ?? [],
                Explanation = q.Explanation?.Trim() ?? "", ImageUrl = string.IsNullOrWhiteSpace(q.ImageUrl) ? null : q.ImageUrl.Trim()
            }).ToList();
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Изменения теста сохранены" });
        }).RequireAuthorization("Teacher").WithSummary("Изменение темы").Produces<MessageInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapDelete("/api/admin/topics/{topicId}", async (string topicId, AppDbContext db, CancellationToken ct) =>
        {
            var topic = await db.Topics.SingleOrDefaultAsync(x => x.Id == topicId, ct);
            if (topic is null) return Results.NotFound(new { code = "not_found", message = "Тест не найден" });
            topic.IsActive = false;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Тест скрыт у студентов; история попыток сохранена" });
        }).RequireAuthorization("Teacher").WithSummary("Скрытие темы").Produces<MessageInfo>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapDelete("/api/admin/topics/{topicId}/permanent", async (string topicId, AppDbContext db, CancellationToken ct) =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var topic = await db.Topics.SingleOrDefaultAsync(x => x.Id == topicId, ct);
            if (topic is null) return Results.NotFound(new ApiError("not_found", "Тест не найден"));
            await db.Attempts.Where(x => x.TopicId == topicId).ExecuteDeleteAsync(ct);
            db.Topics.Remove(topic);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(new MessageInfo("Тест и связанные попытки удалены навсегда"));
        }).RequireAuthorization("Teacher").WithSummary("Удалить тест, вопросы и связанные попытки навсегда")
          .Produces<MessageInfo>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapPost("/api/admin/topics/{topicId}/restore", async (string topicId, AppDbContext db, CancellationToken ct) =>
        {
            var topic = await db.Topics.SingleOrDefaultAsync(x => x.Id == topicId, ct);
            if (topic is null) return Results.NotFound(new { code = "not_found", message = "Тест не найден" });
            topic.IsActive = true;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Тест снова доступен студентам" });
        }).RequireAuthorization("Teacher").WithSummary("Восстановление темы").Produces<MessageInfo>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapPost("/api/admin/import", async (HttpRequest request, AppDbContext db, IWebHostEnvironment env, CancellationToken ct) =>
        {
            var isExcelUpload = request.ContentType?.StartsWith("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase) == true;
            var isZipUpload = request.ContentType?.StartsWith("application/zip", StringComparison.OrdinalIgnoreCase) == true;
            if (!isExcelUpload && !isZipUpload) return Results.BadRequest(new { code = "invalid_request", message = "Загрузите Excel-книгу .xlsx или ZIP с книгой и изображениями" });
            var limit = isExcelUpload ? WorkbookLimitBytes : ArchiveLimitBytes;
            var tooLarge = isExcelUpload ? "Excel-книга не должна превышать 10 МБ" : $"Архив не должен превышать {ArchiveLimitMb} МБ";
            if (request.ContentLength > limit) return Results.Json(new { code = "invalid_request", message = tooLarge }, statusCode: 413);
            SetImportBodyLimit(request, limit);

            try
            {
                await using var buffer = OpenImportBuffer();
                await request.Body.CopyToAsync(buffer, ct);
                if (buffer.Length > limit) return Results.Json(new { code = "invalid_request", message = tooLarge }, statusCode: 413);
                Stream packageStream = buffer;
                using var packageBuffer = isExcelUpload ? new MemoryStream() : null;
                if (isExcelUpload)
                {
                    using (var package = new ZipArchive(packageBuffer!, ZipArchiveMode.Create, leaveOpen: true))
                    {
                        var workbookEntry = package.CreateEntry("tests.xlsx");
                        buffer.Position = 0;
                        await using var target = workbookEntry.Open();
                        await buffer.CopyToAsync(target, ct);
                    }
                    packageBuffer!.Position = 0;
                    packageStream = packageBuffer;
                }
                packageStream.Position = 0;
                using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read);
                if (archive.Entries.Sum(entry => entry.Length) > UnpackedLimitBytes) return Results.BadRequest(new { code = "invalid_request", message = $"Суммарный распакованный размер файлов в ZIP не должен превышать {UnpackedLimitMb} МБ" });
                ImportManifest? manifest;
                var manifestEntry = archive.GetEntry("manifest.json");
                if (manifestEntry is not null)
                {
                    if (manifestEntry.Length > 2_000_000) return Results.BadRequest(new { code = "invalid_request", message = "Файл manifest.json не должен превышать 2 МБ" });
                    await using var stream = manifestEntry.Open();
                    manifest = await JsonSerializer.DeserializeAsync<ImportManifest>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
                }
                else
                {
                    var excelEntry = archive.GetEntry("tests.xlsx") ?? archive.Entries.FirstOrDefault(x => x.FullName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
                    if (excelEntry is null || excelEntry.Length > 10_000_000) return Results.BadRequest(new { code = "invalid_request", message = "Добавьте в ZIP книгу Excel размером до 10 МБ с именем tests.xlsx" });
                    await using var excelStream = excelEntry.Open();
                    using var excelBuffer = new MemoryStream(); await excelStream.CopyToAsync(excelBuffer, ct); excelBuffer.Position = 0;
                    var excel = ExcelImportParser.Parse(excelBuffer);
                    var title = excel.TopicTitle.Trim();
                    var sameTitle = (await db.Topics.AsNoTracking().Select(x => new { x.Id, x.Title }).ToListAsync(ct))
                        .Where(x => string.Equals(x.Title.Trim(), title, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (sameTitle.Count > 1)
                        return Results.BadRequest(new { code = "duplicate_topic_title", message = "В базе уже есть несколько тестов с таким названием. Сначала переименуйте дубликаты." });
                    var resolvedTopicId = excel.TopicId?.Trim();
                    if (string.IsNullOrWhiteSpace(resolvedTopicId))
                    {
                        resolvedTopicId = sameTitle.SingleOrDefault()?.Id;
                        if (resolvedTopicId is null)
                        {
                            var normalizedTitle = title.ToLowerInvariant();
                            var suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedTitle))).ToLowerInvariant()[..16];
                            resolvedTopicId = $"test-{suffix}";
                        }
                    }
                    if (sameTitle.Any(x => !string.Equals(x.Id, resolvedTopicId, StringComparison.Ordinal)))
                        return Results.BadRequest(new { code = "duplicate_topic_title", message = "Тест с таким названием уже существует. Используйте его ID для обновления или измените название." });
                    manifest = new ImportManifest(
                        new ImportTopic(resolvedTopicId, title, excel.TopicDescription, excel.SortOrder),
                        excel.Questions.Select(x => new ImportQuestion(x.Type, x.Text, x.Hint, x.Options, x.CorrectAnswers, x.AcceptedTextAnswers, x.Explanation, x.Image)).ToList(),
                        excel.Faces is null ? null : new ImportMemory(excel.Faces.Select(x => new ImportFace(x.Id, x.Image)).ToList(), excel.Plates!.Select(x => new ImportPlate(x.Id, x.Value)).ToList()));
                }
                if (manifest?.Topic is null || manifest.Questions is null || manifest.Questions.Count is < 1 or > 500)
                    return Results.BadRequest(new { code = "invalid_request", message = "В manifest.json нужна тема и от 1 до 500 вопросов" });
                if (manifest.Memory is not null)
                    return Results.BadRequest(new { code = "invalid_request", message = "Набор лиц и номеров загружается отдельно через режим «Лица и номера»" });
                var topicId = manifest.Topic.Id?.Trim() ?? "";
                if (!Regex.IsMatch(topicId, "^[a-z0-9-]{1,40}$") || string.IsNullOrWhiteSpace(manifest.Topic.Title))
                    return Results.BadRequest(new { code = "invalid_request", message = "ID темы: латинские буквы, цифры и дефис; название обязательно" });
                for (var index = 0; index < manifest.Questions.Count; index++)
                {
                    var question = manifest.Questions[index];
                    var error = ValidateQuestion(new UpdateQuestionRequest(question.Type, question.Text, question.Hint,
                        question.Options, question.CorrectAnswers, question.AcceptedTextAnswers, question.Explanation, question.Image), index);
                    if (error is not null) return Results.BadRequest(new { code = "invalid_request", message = error });
                    if (!string.IsNullOrWhiteSpace(question.Image) && (!question.Image.Replace('\\', '/').StartsWith("images/", StringComparison.Ordinal) || !archive.Entries.Any(x => x.FullName.Replace('\\', '/').Equals(question.Image.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))))
                        return Results.BadRequest(new { code = "invalid_request", message = $"Изображение вопроса не найдено в архиве: {question.Image}" });
                }

                var uploadRoot = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", topicId);
                foreach (var entry in archive.Entries.Where(x => !string.IsNullOrEmpty(x.Name) && x.FullName.StartsWith("images/", StringComparison.Ordinal)))
                {
                    if (entry.Length > 8_000_000) return Results.BadRequest(new { code = "invalid_request", message = $"Изображение {entry.Name} превышает 8 МБ" });
                    var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif")) return Results.BadRequest(new { code = "invalid_request", message = $"Неподдерживаемый формат изображения: {entry.Name}" });
                }

                Directory.CreateDirectory(uploadRoot);
                foreach (var entry in archive.Entries.Where(x => !string.IsNullOrEmpty(x.Name) && x.FullName.StartsWith("images/", StringComparison.Ordinal)))
                {
                    var safeName = Regex.Replace(Path.GetFileNameWithoutExtension(entry.Name), "[^a-zA-Z0-9_-]", "_") + Path.GetExtension(entry.Name).ToLowerInvariant();
                    var destination = Path.Combine(uploadRoot, safeName);
                    await using var source = entry.Open(); await using var target = File.Create(destination); await source.CopyToAsync(target, ct);
                }
                var topic = await db.Topics.Include(x => x.Questions).FirstOrDefaultAsync(x => x.Id == topicId, ct);
                if (topic is null) { topic = new Topic { Id = topicId }; db.Topics.Add(topic); }
                topic.Title = manifest.Topic.Title.Trim();
                if (manifest.Topic.Description is not null) topic.Description = manifest.Topic.Description.Trim();
                if (manifest.Topic.SortOrder.HasValue) topic.SortOrder = manifest.Topic.SortOrder.Value;
                topic.IsActive = true;
                db.Questions.RemoveRange(topic.Questions);
                topic.Questions = manifest.Questions.Select((q, index) => new Question
                {
                    TopicId = topicId, SortOrder = index, Type = q.Type, Text = q.Text.Trim(), Hint = q.Hint, Options = q.Options ?? [],
                    CorrectAnswers = q.CorrectAnswers ?? [], AcceptedTextAnswers = q.AcceptedTextAnswers ?? [], Explanation = q.Explanation ?? "",
                    ImageUrl = string.IsNullOrWhiteSpace(q.Image) ? null : "/uploads/" + topicId + "/" + Regex.Replace(Path.GetFileNameWithoutExtension(q.Image), "[^a-zA-Z0-9_-]", "_") + Path.GetExtension(q.Image).ToLowerInvariant()
                }).ToList();
                await db.SaveChangesAsync(ct);
                return Results.Ok(new { topicId, questionCount = manifest.Questions.Count, message = $"Загружено вопросов: {manifest.Questions.Count}" });
            }
            catch (JsonException) { return Results.BadRequest(new { code = "invalid_request", message = "Не удалось прочитать manifest.json" }); }
            catch (InvalidDataException ex) { return Results.BadRequest(new { code = "invalid_request", message = ex.Message }); }
        }).RequireAuthorization("Teacher").WithSummary("Импорт вопросов").Produces<TopicImportInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(413).Produces<ApiError>(500);

        routes.MapPost("/api/admin/import-memory", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (request.ContentType?.StartsWith("application/zip", StringComparison.OrdinalIgnoreCase) != true)
                return Results.BadRequest(new { code = "invalid_request", message = "Для отдельной загрузки памяти нужен ZIP с memory.xlsx и папкой images/" });
            var tooLarge = $"Архив не должен превышать {ArchiveLimitMb} МБ";
            if (request.ContentLength > ArchiveLimitBytes) return Results.Json(new { code = "invalid_request", message = tooLarge }, statusCode: 413);
            SetImportBodyLimit(request, ArchiveLimitBytes);

            try
            {
                await using var buffer = OpenImportBuffer();
                await request.Body.CopyToAsync(buffer, ct);
                if (buffer.Length > ArchiveLimitBytes) return Results.Json(new { code = "invalid_request", message = tooLarge }, statusCode: 413);
                buffer.Position = 0;
                using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
                if (archive.Entries.Sum(entry => entry.Length) > UnpackedLimitBytes)
                    return Results.BadRequest(new { code = "invalid_request", message = $"Суммарный распакованный размер файлов в ZIP не должен превышать {UnpackedLimitMb} МБ" });

                var workbookEntry = archive.GetEntry("memory.xlsx")
                    ?? archive.Entries.FirstOrDefault(entry => entry.FullName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
                if (workbookEntry is null || workbookEntry.Length > 10_000_000)
                    return Results.BadRequest(new { code = "invalid_request", message = "Добавьте в архив Excel-книгу memory.xlsx размером до 10 МБ" });
                await using var excelStream = workbookEntry.Open();
                var memory = ExcelImportParser.ParseMemory(excelStream);

                var imageEntries = archive.Entries
                    .Where(entry => !string.IsNullOrEmpty(entry.Name) && entry.FullName.Replace('\\', '/').StartsWith("images/", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var imagePaths = imageEntries.Select(entry => entry.FullName.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var expectedImages = memory.Faces.Select(face => face.Image.Replace('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (expectedImages.Any(image => !imagePaths.Contains(image)))
                    return Results.BadRequest(new { code = "invalid_request", message = "Не найдены все фотографии из столбца «Файл». Проверьте папку images/ в ZIP." });

                var safeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in imageEntries)
                {
                    var path = entry.FullName.Replace('\\', '/');
                    if (!path.StartsWith("images/", StringComparison.OrdinalIgnoreCase) || path[7..].Contains('/'))
                        return Results.BadRequest(new { code = "invalid_request", message = "Изображения должны лежать непосредственно в папке images/, без вложенных папок" });
                    if (entry.Length > 8_000_000) return Results.BadRequest(new { code = "invalid_request", message = $"Изображение {entry.Name} превышает 8 МБ" });
                    var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
                    if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif"))
                        return Results.BadRequest(new { code = "invalid_request", message = $"Неподдерживаемый формат изображения: {entry.Name}" });
                    var safeName = Regex.Replace(Path.GetFileNameWithoutExtension(entry.Name), "[^a-zA-Z0-9_-]", "_") + extension;
                    if (!safeNames.Add(safeName)) return Results.BadRequest(new { code = "invalid_request", message = "После нормализации имена файлов изображений должны быть уникальными" });
                }

                var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
                var memoryImageRoot = Path.Combine(webRoot, "uploads", "memory");
                Directory.CreateDirectory(memoryImageRoot);
                foreach (var entry in imageEntries)
                {
                    var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
                    var safeName = Regex.Replace(Path.GetFileNameWithoutExtension(entry.Name), "[^a-zA-Z0-9_-]", "_") + extension;
                    await using var source = entry.Open();
                    await using var target = File.Create(Path.Combine(memoryImageRoot, safeName));
                    await source.CopyToAsync(target, ct);
                }

                var poolFaces = memory.Faces.Select(face => new
                {
                    id = face.Id,
                    imageUrl = "/uploads/memory/" + Regex.Replace(Path.GetFileNameWithoutExtension(face.Image), "[^a-zA-Z0-9_-]", "_") + Path.GetExtension(face.Image).ToLowerInvariant()
                });
                var poolPlates = memory.Plates.Select(plate => new { id = plate.Id, value = plate.Value });
                var poolJson = JsonSerializer.Serialize(new { faces = poolFaces, plates = poolPlates });
                var poolPath = Path.Combine(webRoot, "uploads", "memory-pool.json");
                var temporaryPoolPath = poolPath + ".tmp";
                await File.WriteAllTextAsync(temporaryPoolPath, poolJson, ct);
                File.Move(temporaryPoolPath, poolPath, overwrite: true);

                return Results.Ok(new { faceCount = memory.Faces.Count, plateCount = memory.Plates.Count, message = $"Загружено: лиц — {memory.Faces.Count}, номеров — {memory.Plates.Count}" });
            }
            catch (InvalidDataException ex) { return Results.BadRequest(new { code = "invalid_request", message = ex.Message }); }
        }).RequireAuthorization("Teacher").WithSummary("Импорт памяти").Produces<MemoryImportInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(413).Produces<ApiError>(500);
    }

    internal static string? ValidateNewTopic(UpdateTopicRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 120 || (request.Description?.Length ?? 0) > 500 || request.Questions is null || request.Questions.Count is < 1 or > 500)
            return "Укажите название (до 120 символов), описание (до 500 символов) и от 1 до 500 вопросов.";
        for (var index = 0; index < request.Questions.Count; index++)
        {
            var q = request.Questions[index];
            var error = ValidateQuestion(q, index);
            if (error is not null) return error;
        }
        return null;
    }

    internal static string? ValidateQuestion(UpdateQuestionRequest q, int index)
    {
        var prefix = $"Вопрос {index + 1}: ";
        if (string.IsNullOrWhiteSpace(q.Text) || q.Text.Length > 2000 ||
            q.Type is not ("single" or "multi" or "text" or "image" or "boolean" or "matching" or "order" or "gaps" or "number" or "essay"))
            return prefix + "проверьте текст и тип.";
        if (q.Type == "essay") return null;
        if (q.Type is "text" or "gaps" or "number")
        {
            if (q.AcceptedTextAnswers is not { Length: > 0 } || q.AcceptedTextAnswers.Any(string.IsNullOrWhiteSpace))
                return prefix + "добавьте ответы.";
            if (q.Type == "gaps" && Regex.Matches(q.Text, "___").Count != q.AcceptedTextAnswers.Length)
                return prefix + "число пропусков должно совпадать с числом ответов.";
            if (q.Type == "number" && (q.AcceptedTextAnswers.Length > 2 ||
                !double.TryParse(q.AcceptedTextAnswers[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) ||
                (q.AcceptedTextAnswers.Length == 2 && (!double.TryParse(q.AcceptedTextAnswers[1].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tolerance) || !double.IsFinite(tolerance) || tolerance < 0))))
                return prefix + "укажите число и неотрицательную погрешность.";
            return null;
        }
        if (q.Options is not { Length: >= 2 } || q.Options.Any(string.IsNullOrWhiteSpace) || q.CorrectAnswers is not { Length: > 0 } ||
            q.CorrectAnswers.Any(a => a < 0 || a >= q.Options.Length) || q.CorrectAnswers.Distinct().Count() != q.CorrectAnswers.Length ||
            ((q.Type is "single" or "image" or "boolean") && q.CorrectAnswers.Length != 1))
            return prefix + "проверьте варианты и правильные ответы.";
        if (q.Type is "matching" or "order" && (q.CorrectAnswers.Length != q.Options.Length || !q.CorrectAnswers.SequenceEqual(Enumerable.Range(0, q.Options.Length))))
            return prefix + "укажите элементы в правильном порядке.";
        if (q.Type == "matching" && q.Options.Any(x => !MatchingPairs.TryNormalize(x, out _)))
            return prefix + "разделяйте термин и определение знаком |, / или \\.";
        if (q.Type == "image" && string.IsNullOrWhiteSpace(q.ImageUrl)) return prefix + "загрузите изображение.";
        return null;
    }

}
