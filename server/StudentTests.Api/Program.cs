using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Claims;
using StudentTests.Api.Data;
using StudentTests.Api.Models;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "ПрофПрактика API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer",
        Description = "Access token мобильного приложения"
    });
    options.OperationFilter<AuthorizedOperationFilter>();
});
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? "Host=localhost;Port=5432;Database=student_tests;Username=student_tests;Password=student_tests_dev";

var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.EnableDynamicJson();
var dataSource = dataSourceBuilder.Build();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(dataSource));
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = "SessionOrMobile";
    options.DefaultChallengeScheme = "SessionOrMobile";
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
}).AddPolicyScheme("SessionOrMobile", null, options =>
{
    options.ForwardDefaultSelector = context => context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        ? MobileTokens.Scheme : CookieAuthenticationDefaults.AuthenticationScheme;
}).AddScheme<AuthenticationSchemeOptions, MobileBearerHandler>(MobileTokens.Scheme, _ => { })
.AddCookie(options =>
{
    options.Cookie.Name = "student-tests-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.Events.OnValidatePrincipal = async context =>
    {
        var claim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await db.Users.AnyAsync(user => user.Id == userId, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    };
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
builder.Services.AddAuthorization(options => options.AddPolicy("Teacher", policy => policy.RequireAuthenticatedUser().RequireRole("teacher")));
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
// Protect both the Swagger UI and its OpenAPI document.
var swaggerUser = app.Configuration["Swagger:Username"];
var swaggerPassword = app.Configuration["Swagger:Password"];
if (!app.Environment.IsDevelopment() && (string.IsNullOrWhiteSpace(swaggerUser) || string.IsNullOrWhiteSpace(swaggerPassword)))
    app.Logger.LogWarning("Swagger credentials are not configured; documentation is disabled.");
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api/swagger")) { await next(); return; }
    if (string.IsNullOrWhiteSpace(swaggerUser) || string.IsNullOrWhiteSpace(swaggerPassword))
    {
        if (app.Environment.IsDevelopment()) { await next(); return; }
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    var header = context.Request.Headers.Authorization.ToString();
    var valid = false;
    if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
    {
        try
        {
            var supplied = Convert.FromBase64String(header[6..].Trim());
            var expected = System.Text.Encoding.UTF8.GetBytes(swaggerUser + ":" + swaggerPassword);
            valid = CryptographicOperations.FixedTimeEquals(SHA256.HashData(supplied), SHA256.HashData(expected));
        }
        catch (FormatException) { }
    }
    if (!valid)
    {
        context.Response.Headers.WWWAuthenticate = "Basic realm=\"Swagger\", charset=\"UTF-8\"";
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseSwagger(options =>
{
    options.RouteTemplate = "api/swagger/{documentName}/swagger.json";
    options.PreSerializeFilters.Add((document, request) =>
    {
        document.Servers = [
            new OpenApiServer { Url = "https://profpractica.ru", Description = "Рабочий VPS" },
            new OpenApiServer { Url = "http://localhost:5080", Description = "Локальный API" }
        ];
    });
});
app.UseSwaggerUI(options =>
{
    options.RoutePrefix = "api/swagger";
    options.SwaggerEndpoint("/api/swagger/v1/swagger.json", "ПрофПрактика API v1");
    options.DocumentTitle = "ПрофПрактика API";
});
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
Directory.CreateDirectory(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "uploads"));
app.UseStaticFiles();

app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
{
    var databaseAvailable = await db.Database.CanConnectAsync(ct);
    return Results.Ok(new { status = "ok", database = databaseAvailable ? "connected" : "unavailable" });
});

app.MapGet("/api/auth/me", (ClaimsPrincipal principal) => Results.Ok(new UserDto(
    principal.FindFirstValue(ClaimTypes.NameIdentifier)!, principal.FindFirstValue(ClaimTypes.Name)!,
    principal.FindFirstValue("login") ?? principal.FindFirstValue(ClaimTypes.Email)!, principal.FindFirstValue(ClaimTypes.Role)!))).RequireAuthorization();

app.MapGet("/api/auth/password-policy", (IWebHostEnvironment env) => Results.Ok(new
{
    studentMinLength = env.IsDevelopment() ? 4 : 4
}));

app.MapPost("/api/auth/register", async (RegisterRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
{
    var login = request.Login.Trim().ToLowerInvariant();
    var name = request.DisplayName.Trim();
    // Keep student password requirements the same locally and in production.
    var minimumPasswordLength = 4;
    if (name.Length is < 2 or > 120 || login.Length is < 3 or > 80 || !Regex.IsMatch(login, @"^[\p{L}\p{N}._@+-]+$") || request.Password.Length < minimumPasswordLength || request.Password.Length > 128)
        return Results.BadRequest(new { message = $"Проверьте имя и логин (3–80 букв, цифр или . _ @ + -); пароль должен содержать не менее {minimumPasswordLength} символов" });
    if (await db.Users.AnyAsync(x => x.Login == login || x.Email == login, ct)) return Results.Conflict(new { message = "Такой логин уже занят" });
    var user = new AppUser { Id = Guid.NewGuid(), Login = login, Email = login, DisplayName = name, Role = "student", CreatedAt = DateTimeOffset.UtcNow };
    user.PasswordHash = new PasswordHasher<AppUser>().HashPassword(user, request.Password);
    db.Users.Add(user);
    try { await db.SaveChangesAsync(ct); }
    catch (DbUpdateException) { return Results.Conflict(new { message = "Такой логин уже занят" }); }
    await SignIn(http, user);
    return Results.Ok(ToUserDto(user));
});

app.MapPost("/api/auth/login", async (LoginRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
{
    var login = request.Login.Trim().ToLowerInvariant();
    var user = await db.Users.SingleOrDefaultAsync(x => x.Login == login || x.Email == login, ct);
    if (user is null || new PasswordHasher<AppUser>().VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        return Results.Json(new { message = "Логин или пароль неверны" }, statusCode: StatusCodes.Status401Unauthorized);
    await SignIn(http, user);
    return Results.Ok(ToUserDto(user));
});

app.MapPost("/api/auth/logout", async (HttpContext http) => { await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); return Results.NoContent(); }).RequireAuthorization();

app.MapPost("/api/auth/mobile/login", async (LoginRequest request, AppDbContext db, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrEmpty(request.Password))
        return Results.BadRequest(new { message = "Укажите логин и пароль" });
    var login = request.Login.Trim().ToLowerInvariant();
    var user = await db.Users.SingleOrDefaultAsync(x => x.Login == login || x.Email == login, ct);
    if (user is null || new PasswordHasher<AppUser>().VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        return Results.Json(new { message = "Логин или пароль неверны" }, statusCode: StatusCodes.Status401Unauthorized);
    var (session, response) = MobileTokens.Create(user.Id);
    db.MobileSessions.Add(session);
    await db.SaveChangesAsync(ct);
    return Results.Ok(response);
});

app.MapPost("/api/auth/mobile/refresh", async (MobileRefreshRequest request, AppDbContext db, CancellationToken ct) =>
{
    if (string.IsNullOrEmpty(request.RefreshToken) || request.RefreshToken.Length != 64) return Results.Unauthorized();
    var hash = MobileTokens.Hash(request.RefreshToken);
    var now = DateTimeOffset.UtcNow;
    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    var existing = await db.MobileSessions.AsNoTracking().SingleOrDefaultAsync(x => x.RefreshHash == hash && x.RefreshExpiresAt > now, ct);
    if (existing is null) return Results.Unauthorized();
    // Consume the old refresh token once, even when two requests arrive together.
    var removed = await db.MobileSessions.Where(x => x.Id == existing.Id && x.RefreshHash == hash)
        .ExecuteDeleteAsync(ct);
    if (removed != 1) return Results.Unauthorized();
    var (session, response) = MobileTokens.Create(existing.UserId);
    db.MobileSessions.Add(session);
    await db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    return Results.Ok(response);
});

app.MapPost("/api/auth/mobile/logout", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
{
    var header = http.Request.Headers.Authorization.ToString();
    if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return Results.Unauthorized();
    var hash = MobileTokens.Hash(header[7..].Trim());
    await db.MobileSessions.Where(x => x.AccessHash == hash).ExecuteDeleteAsync(ct);
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/memory-items", async (IWebHostEnvironment env, CancellationToken ct) =>
{
    var file = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", "memory-pool.json");
    if (!File.Exists(file)) return Results.NotFound();
    return Results.Text(await File.ReadAllTextAsync(file, ct), "application/json");
});

app.MapGet("/api/admin/memory", async (IWebHostEnvironment env, CancellationToken ct) =>
    Results.Ok(await MemoryPoolStore.Read(env, ct))).RequireAuthorization("Teacher");

app.MapPost("/api/admin/memory/plates", async (MemoryPlateRequest request, IWebHostEnvironment env, CancellationToken ct) =>
{
    var value = request.Value?.Trim().ToUpperInvariant();
    if (!MemoryPoolStore.ValidPlate(value)) return Results.BadRequest(new { message = "Укажите номер в формате А123ВС 77." });
    await MemoryPoolStore.Gate.WaitAsync(ct);
    try
    {
        var pool = await MemoryPoolStore.Read(env, ct);
        if (pool.Plates.Any(p => string.Equals(p.Value, value, StringComparison.OrdinalIgnoreCase)))
            return Results.Conflict(new { message = "Такой номер уже добавлен." });
        var plate = new MemoryPlate(Guid.NewGuid().ToString("N"), value!);
        pool.Plates.Add(plate);
        await MemoryPoolStore.Save(env, pool, ct);
        return Results.Ok(plate);
    }
    finally { MemoryPoolStore.Gate.Release(); }
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/memory/faces", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
{
    if (!request.HasFormContentType || request.ContentLength is > 5_100_000)
        return Results.BadRequest(new { message = "Передайте фотографию до 5 МБ." });
    var form = await request.ReadFormAsync(ct);
    var file = form.Files.GetFile("image");
    if (file is null || file.Length is < 1 or > 5_000_000)
        return Results.BadRequest(new { message = "Выберите фотографию до 5 МБ." });
    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif"))
        return Results.BadRequest(new { message = "Поддерживаются JPG, PNG, WEBP и GIF." });
    await using var source = file.OpenReadStream();
    var signature = new byte[12];
    var read = await source.ReadAtLeastAsync(signature, 12, throwOnEndOfStream: false, cancellationToken: ct);
    var valid = read >= 12 && (extension switch
    {
        ".jpg" or ".jpeg" => signature[0] == 0xff && signature[1] == 0xd8 && signature[2] == 0xff,
        ".png" => signature.AsSpan(0, 8).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10 }),
        ".webp" => signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) && signature.AsSpan(8, 4).SequenceEqual("WEBP"u8),
        ".gif" => signature.AsSpan(0, 6).SequenceEqual("GIF87a"u8) || signature.AsSpan(0, 6).SequenceEqual("GIF89a"u8),
        _ => false
    });
    if (!valid) return Results.BadRequest(new { message = "Содержимое файла не соответствует формату изображения." });
    await MemoryPoolStore.Gate.WaitAsync(ct);
    try
    {
        var pool = await MemoryPoolStore.Read(env, ct);
        var id = Guid.NewGuid().ToString("N");
        var name = id + extension;
        var dir = Path.Combine(MemoryPoolStore.Root(env), "memory");
        Directory.CreateDirectory(dir);
        await using (var target = File.Create(Path.Combine(dir, name)))
        {
            await target.WriteAsync(signature.AsMemory(0, read), ct);
            await source.CopyToAsync(target, ct);
        }
        var face = new MemoryFace(id, "/uploads/memory/" + name);
        pool.Faces.Add(face);
        await MemoryPoolStore.Save(env, pool, ct);
        return Results.Ok(face);
    }
    finally { MemoryPoolStore.Gate.Release(); }
}).RequireAuthorization("Teacher");

app.MapDelete("/api/admin/memory/{kind}/{id}", async (string kind, string id, IWebHostEnvironment env, CancellationToken ct) =>
{
    if (kind is not ("faces" or "plates")) return Results.BadRequest();
    await MemoryPoolStore.Gate.WaitAsync(ct);
    try
    {
        var pool = await MemoryPoolStore.Read(env, ct);
        var face = kind == "faces" ? pool.Faces.FirstOrDefault(x => x.Id == id) : null;
        var removed = kind == "faces" ? pool.Faces.RemoveAll(x => x.Id == id) : pool.Plates.RemoveAll(x => x.Id == id);
        if (removed == 0) return Results.NotFound(new { message = "Элемент не найден." });
        await MemoryPoolStore.Save(env, pool, ct);
        if (face is not null && face.ImageUrl.StartsWith("/uploads/memory/", StringComparison.Ordinal) &&
            !pool.Faces.Any(x => x.ImageUrl == face.ImageUrl))
        {
            var name = face.ImageUrl["/uploads/memory/".Length..];
            if (name == Path.GetFileName(name) && !name.Contains('\\') && name != "..")
            {
                var path = Path.Combine(MemoryPoolStore.Root(env), "memory", name);
                if (File.Exists(path)) File.Delete(path);
            }
        }
        return Results.NoContent();
    }
    finally { MemoryPoolStore.Gate.Release(); }
}).RequireAuthorization("Teacher");

app.MapGet("/api/topics", async (AppDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Topics.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.SortOrder)
        .Select(x => new TopicDto(x.Id, x.Title, x.Description, x.Questions.Count))
        .ToListAsync(ct)));

app.MapGet("/api/topics/{topicId}/questions", async (string topicId, int? count, AppDbContext db, CancellationToken ct) =>
{
    if (!await db.Topics.AnyAsync(x => x.Id == topicId && x.IsActive, ct)) return Results.NotFound(new { message = "Тема не найдена" });
    var query = db.Questions.AsNoTracking().Where(x => x.TopicId == topicId).OrderBy(x => x.SortOrder);
    var questions = await query.Take(Math.Clamp(count ?? 100, 1, 100)).Select(x => new QuestionDto(
        x.Id, x.Type, x.Text, x.Hint, x.Options, x.CorrectAnswers, x.AcceptedTextAnswers, x.Explanation, x.ImageUrl)).ToListAsync(ct);
    return Results.Ok(questions);
});

app.MapGet("/api/admin/topics", async (AppDbContext db, CancellationToken ct) =>
{
    var topics = await db.Topics.AsNoTracking().Include(x => x.Questions).OrderBy(x => x.SortOrder).ThenBy(x => x.Title).ToListAsync(ct);
    return Results.Ok(topics.Select(x => new AdminTopicDto(x.Id, x.Title, x.Description, x.SortOrder, x.IsActive,
        x.Questions.OrderBy(q => q.SortOrder).Select(q => new AdminQuestionDto(q.Type, q.Text, q.Hint, q.Options, q.CorrectAnswers,
            q.AcceptedTextAnswers, q.Explanation, q.ImageUrl)).ToList())));
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/question-images", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
{
    if (!request.HasFormContentType || request.ContentLength is > 5_100_000)
        return Results.BadRequest(new { message = "Передайте изображение до 5 МБ." });
    var file = (await request.ReadFormAsync(ct)).Files.GetFile("image");
    if (file is null || file.Length is < 12 or > 5_000_000)
        return Results.BadRequest(new { message = "Выберите изображение до 5 МБ." });
    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    await using var source = file.OpenReadStream();
    var signature = new byte[12];
    await source.ReadExactlyAsync(signature, ct);
    if (!QuestionImages.Matches(extension, signature))
        return Results.BadRequest(new { message = "Поддерживаются JPG, PNG, WEBP и GIF." });
    var dir = Path.Combine(MemoryPoolStore.Root(env), "questions");
    Directory.CreateDirectory(dir);
    var name = Guid.NewGuid().ToString("N") + extension;
    await using (var target = File.Create(Path.Combine(dir, name)))
    {
        await target.WriteAsync(signature, ct);
        await source.CopyToAsync(target, ct);
    }
    return Results.Ok(new { imageUrl = "/uploads/questions/" + name });
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/topics", async (UpdateTopicRequest request, AppDbContext db, CancellationToken ct) =>
{
    var error = ValidateNewTopic(request);
    if (error is not null) return Results.BadRequest(new { message = error });
    var topicId = Guid.NewGuid().ToString("N");
    if (request.Questions!.Any(q => !QuestionImages.AllowedUrl(q.ImageUrl)))
        return Results.BadRequest(new { message = "Загрузите изображение через редактор." });
    var topic = new Topic
    {
        Id = topicId, Title = request.Title.Trim(), Description = request.Description?.Trim() ?? "",
        SortOrder = request.SortOrder, IsActive = true,
        Questions = request.Questions!.Select((q, index) => new Question
        {
            TopicId = topicId, SortOrder = index, Type = q.Type, Text = q.Text.Trim(),
            Hint = string.IsNullOrWhiteSpace(q.Hint) ? null : q.Hint.Trim(),
            Options = q.Options?.Select(x => x.Trim()).ToArray() ?? [],
            CorrectAnswers = q.CorrectAnswers ?? [],
            AcceptedTextAnswers = q.AcceptedTextAnswers?.Select(x => x.Trim()).ToArray() ?? [],
            Explanation = q.Explanation?.Trim() ?? "", ImageUrl = string.IsNullOrWhiteSpace(q.ImageUrl) ? null : q.ImageUrl
        }).ToList()
    };
    db.Topics.Add(topic);
    await db.SaveChangesAsync(ct);
    return Results.Created($"/api/admin/topics/{topicId}", new { id = topicId, message = "Тест создан" });
}).RequireAuthorization("Teacher");

app.MapPut("/api/admin/topics/{topicId}", async (string topicId, UpdateTopicRequest request, AppDbContext db, CancellationToken ct) =>
{
    var topic = await db.Topics.Include(x => x.Questions).SingleOrDefaultAsync(x => x.Id == topicId, ct);
    if (topic is null) return Results.NotFound(new { message = "Тест не найден" });
    if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 120 || (request.Description?.Length ?? 0) > 500 || request.Questions is null || request.Questions.Count is < 1 or > 500)
        return Results.BadRequest(new { message = "Укажите название (до 120 символов), описание (до 500 символов) и от 1 до 500 вопросов." });

    for (var index = 0; index < request.Questions.Count; index++)
    {
        var q = request.Questions[index];
        var error = ValidateQuestion(q, index);
        if (error is not null) return Results.BadRequest(new { message = error });
        if (!QuestionImages.AllowedUrl(q.ImageUrl) && (!q.ImageUrl!.StartsWith($"/uploads/{topicId}/", StringComparison.Ordinal) || q.ImageUrl.Contains("..", StringComparison.Ordinal)))
            return Results.BadRequest(new { message = $"Вопрос {index + 1}: изображение должно быть файлом этой темы, загруженным через Excel/ZIP." });
    }

    topic.Title = request.Title.Trim();
    topic.Description = request.Description?.Trim() ?? "";
    topic.SortOrder = request.SortOrder;
    db.Questions.RemoveRange(topic.Questions);
    topic.Questions = request.Questions.Select((q, index) => new Question
    {
        TopicId = topicId, SortOrder = index, Type = q.Type, Text = q.Text.Trim(), Hint = string.IsNullOrWhiteSpace(q.Hint) ? null : q.Hint.Trim(),
        Options = q.Options?.Select(x => x.Trim()).ToArray() ?? [], CorrectAnswers = q.CorrectAnswers ?? [],
        AcceptedTextAnswers = q.AcceptedTextAnswers?.Select(x => x.Trim()).ToArray() ?? [],
        Explanation = q.Explanation?.Trim() ?? "", ImageUrl = string.IsNullOrWhiteSpace(q.ImageUrl) ? null : q.ImageUrl.Trim()
    }).ToList();
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { message = "Изменения теста сохранены" });
}).RequireAuthorization("Teacher");

app.MapDelete("/api/admin/topics/{topicId}", async (string topicId, AppDbContext db, CancellationToken ct) =>
{
    var topic = await db.Topics.SingleOrDefaultAsync(x => x.Id == topicId, ct);
    if (topic is null) return Results.NotFound(new { message = "Тест не найден" });
    topic.IsActive = false;
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { message = "Тест скрыт у студентов; история попыток сохранена" });
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/topics/{topicId}/restore", async (string topicId, AppDbContext db, CancellationToken ct) =>
{
    var topic = await db.Topics.SingleOrDefaultAsync(x => x.Id == topicId, ct);
    if (topic is null) return Results.NotFound(new { message = "Тест не найден" });
    topic.IsActive = true;
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { message = "Тест снова доступен студентам" });
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/import", async (HttpRequest request, AppDbContext db, IWebHostEnvironment env, CancellationToken ct) =>
{
    var isExcelUpload = request.ContentType?.StartsWith("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", StringComparison.OrdinalIgnoreCase) == true;
    var isZipUpload = request.ContentType?.StartsWith("application/zip", StringComparison.OrdinalIgnoreCase) == true;
    if (!isExcelUpload && !isZipUpload) return Results.BadRequest(new { message = "Загрузите Excel-книгу .xlsx или ZIP с книгой и изображениями" });
    if (request.ContentLength is > 20_000_000) return Results.BadRequest(new { message = "Архив не должен превышать 20 МБ" });

    try
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length > 20_000_000) return Results.BadRequest(new { message = "Архив не должен превышать 20 МБ" });
        Stream packageStream = buffer;
        using var packageBuffer = isExcelUpload ? new MemoryStream() : null;
        if (isExcelUpload)
        {
            if (buffer.Length > 10_000_000) return Results.BadRequest(new { message = "Excel-книга не должна превышать 10 МБ" });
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
        if (archive.Entries.Sum(entry => entry.Length) > 50_000_000) return Results.BadRequest(new { message = "Суммарный распакованный размер файлов в ZIP не должен превышать 50 МБ" });
        ImportManifest? manifest;
        var manifestEntry = archive.GetEntry("manifest.json");
        if (manifestEntry is not null)
        {
            if (manifestEntry.Length > 2_000_000) return Results.BadRequest(new { message = "Файл manifest.json не должен превышать 2 МБ" });
            await using var stream = manifestEntry.Open();
            manifest = await JsonSerializer.DeserializeAsync<ImportManifest>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
        }
        else
        {
            var excelEntry = archive.GetEntry("tests.xlsx") ?? archive.Entries.FirstOrDefault(x => x.FullName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
            if (excelEntry is null || excelEntry.Length > 10_000_000) return Results.BadRequest(new { message = "Добавьте в ZIP книгу Excel размером до 10 МБ с именем tests.xlsx" });
            await using var excelStream = excelEntry.Open();
            using var excelBuffer = new MemoryStream(); await excelStream.CopyToAsync(excelBuffer, ct); excelBuffer.Position = 0;
            var excel = ExcelImportParser.Parse(excelBuffer);
            manifest = new ImportManifest(
                new ImportTopic(excel.TopicId, excel.TopicTitle, excel.TopicDescription, excel.SortOrder),
                excel.Questions.Select(x => new ImportQuestion(x.Type, x.Text, x.Hint, x.Options, x.CorrectAnswers, x.AcceptedTextAnswers, x.Explanation, x.Image)).ToList(),
                excel.Faces is null ? null : new ImportMemory(excel.Faces.Select(x => new ImportFace(x.Id, x.Image)).ToList(), excel.Plates!.Select(x => new ImportPlate(x.Id, x.Value)).ToList()));
        }
        if (manifest?.Topic is null || manifest.Questions is null || manifest.Questions.Count is < 1 or > 500)
            return Results.BadRequest(new { message = "В manifest.json нужна тема и от 1 до 500 вопросов" });
        if (manifest.Memory is not null)
            return Results.BadRequest(new { message = "Набор лиц и номеров загружается отдельно через режим «Лица и номера»" });
        var topicId = manifest.Topic.Id?.Trim() ?? "";
        if (!Regex.IsMatch(topicId, "^[a-z0-9-]{1,40}$") || string.IsNullOrWhiteSpace(manifest.Topic.Title))
            return Results.BadRequest(new { message = "ID темы: латинские буквы, цифры и дефис; название обязательно" });
        foreach (var question in manifest.Questions)
        {
            if (string.IsNullOrWhiteSpace(question.Text) || question.Type is not ("single" or "multi" or "text" or "image"))
                return Results.BadRequest(new { message = "У каждого вопроса должен быть текст и тип single, multi, text или image" });
            if (question.Type is "single" or "multi" or "image" && (question.Options is null || question.Options.Length < 2 || question.CorrectAnswers is null || question.CorrectAnswers.Length == 0 || question.CorrectAnswers.Any(i => i < 0 || i >= question.Options.Length)))
                return Results.BadRequest(new { message = $"Проверьте варианты и индексы правильных ответов: {question.Text}" });
            if (question.Type == "text" && (question.AcceptedTextAnswers is null || question.AcceptedTextAnswers.Length == 0))
                return Results.BadRequest(new { message = $"Добавьте acceptedTextAnswers: {question.Text}" });
            if (!string.IsNullOrWhiteSpace(question.Image) && (!question.Image.Replace('\\', '/').StartsWith("images/", StringComparison.Ordinal) || !archive.Entries.Any(x => x.FullName.Replace('\\', '/').Equals(question.Image.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))))
                return Results.BadRequest(new { message = $"Изображение вопроса не найдено в архиве: {question.Image}" });
        }

        var uploadRoot = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", topicId);
        foreach (var entry in archive.Entries.Where(x => !string.IsNullOrEmpty(x.Name) && x.FullName.StartsWith("images/", StringComparison.Ordinal)))
        {
            if (entry.Length > 8_000_000) return Results.BadRequest(new { message = $"Изображение {entry.Name} превышает 8 МБ" });
            var ext = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif")) return Results.BadRequest(new { message = $"Неподдерживаемый формат изображения: {entry.Name}" });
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
        topic.Title = manifest.Topic.Title.Trim(); topic.Description = manifest.Topic.Description?.Trim() ?? ""; topic.SortOrder = manifest.Topic.SortOrder; topic.IsActive = true;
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
    catch (JsonException) { return Results.BadRequest(new { message = "Не удалось прочитать manifest.json" }); }
    catch (InvalidDataException ex) { return Results.BadRequest(new { message = ex.Message }); }
}).RequireAuthorization("Teacher");

app.MapPost("/api/admin/import-memory", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
{
    if (request.ContentType?.StartsWith("application/zip", StringComparison.OrdinalIgnoreCase) != true)
        return Results.BadRequest(new { message = "Для отдельной загрузки памяти нужен ZIP с memory.xlsx и папкой images/" });
    if (request.ContentLength is > 20_000_000) return Results.BadRequest(new { message = "Архив не должен превышать 20 МБ" });

    try
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length > 20_000_000) return Results.BadRequest(new { message = "Архив не должен превышать 20 МБ" });
        buffer.Position = 0;
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read);
        if (archive.Entries.Sum(entry => entry.Length) > 50_000_000)
            return Results.BadRequest(new { message = "Суммарный распакованный размер файлов в ZIP не должен превышать 50 МБ" });

        var workbookEntry = archive.GetEntry("memory.xlsx")
            ?? archive.Entries.FirstOrDefault(entry => entry.FullName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase));
        if (workbookEntry is null || workbookEntry.Length > 10_000_000)
            return Results.BadRequest(new { message = "Добавьте в архив Excel-книгу memory.xlsx размером до 10 МБ" });
        await using var excelStream = workbookEntry.Open();
        var memory = ExcelImportParser.ParseMemory(excelStream);

        var imageEntries = archive.Entries
            .Where(entry => !string.IsNullOrEmpty(entry.Name) && entry.FullName.Replace('\\', '/').StartsWith("images/", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var imagePaths = imageEntries.Select(entry => entry.FullName.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expectedImages = memory.Faces.Select(face => face.Image.Replace('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (expectedImages.Any(image => !imagePaths.Contains(image)))
            return Results.BadRequest(new { message = "Не найдены все фотографии из столбца «Файл». Проверьте папку images/ в ZIP." });

        var safeNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in imageEntries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (!path.StartsWith("images/", StringComparison.OrdinalIgnoreCase) || path[7..].Contains('/'))
                return Results.BadRequest(new { message = "Изображения должны лежать непосредственно в папке images/, без вложенных папок" });
            if (entry.Length > 8_000_000) return Results.BadRequest(new { message = $"Изображение {entry.Name} превышает 8 МБ" });
            var extension = Path.GetExtension(entry.Name).ToLowerInvariant();
            if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".gif"))
                return Results.BadRequest(new { message = $"Неподдерживаемый формат изображения: {entry.Name}" });
            var safeName = Regex.Replace(Path.GetFileNameWithoutExtension(entry.Name), "[^a-zA-Z0-9_-]", "_") + extension;
            if (!safeNames.Add(safeName)) return Results.BadRequest(new { message = "После нормализации имена файлов изображений должны быть уникальными" });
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
    catch (InvalidDataException ex) { return Results.BadRequest(new { message = ex.Message }); }
}).RequireAuthorization("Teacher");

app.MapPost("/api/attempts", async (CreateAttemptRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
{
    if (!http.User.IsInRole("student")) return Results.Forbid();
    if (request.TotalQuestions < 1 || request.CorrectAnswers < 0 || request.CorrectAnswers > request.TotalQuestions)
        return Results.BadRequest(new { message = "Проверьте количество правильных ответов" });
    if (!await db.Topics.AnyAsync(x => x.Id == request.TopicId, ct)) return Results.NotFound(new { message = "Тема не найдена" });
    var attempt = new Attempt
    {
        TopicId = request.TopicId,
        TotalQuestions = request.TotalQuestions,
        CorrectAnswers = request.CorrectAnswers,
        FeedbackMode = request.FeedbackMode,
        CompletedAt = DateTimeOffset.UtcNow,
        StudentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!),
        MemoryFacesCorrect = request.MemoryFacesCorrect,
        MemoryPlatesCorrect = request.MemoryPlatesCorrect,
        AnswerDetails = JsonSerializer.Serialize(request.Answers ?? [], new JsonSerializerOptions(JsonSerializerDefaults.Web))
    };
    db.Attempts.Add(attempt);
    await db.SaveChangesAsync(ct);
    return Results.Created($"/api/attempts/{attempt.Id}", new AttemptDto(attempt.Id, attempt.TopicId, attempt.TotalQuestions, attempt.CorrectAnswers, attempt.FeedbackMode, attempt.CompletedAt, attempt.MemoryFacesCorrect, attempt.MemoryPlatesCorrect));
}).RequireAuthorization();

app.MapGet("/api/attempts", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
{
    if (!http.User.IsInRole("student")) return Results.Forbid();
    var studentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    return Results.Ok(await db.Attempts.AsNoTracking().Where(x => x.StudentId == studentId).OrderByDescending(x => x.CompletedAt).Take(100)
        .Select(x => new AttemptDto(x.Id, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect))
        .ToListAsync(ct));
}).RequireAuthorization();

app.MapGet("/api/teacher/attempts", async (AppDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Attempts.AsNoTracking().OrderByDescending(x => x.CompletedAt).Take(500)
        .Select(x => new TeacherAttemptDto(x.Id, x.Student == null ? "Без профиля" : x.Student.DisplayName, x.Student == null ? "" : x.Student.Login,
            x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails))
        .ToListAsync(ct))).RequireAuthorization("Teacher");

app.MapPost("/api/teacher/attempts/{id:int}/review", async (int id, ReviewAnswerRequest request, AppDbContext db, CancellationToken ct) =>
{
    var attempt = await db.Attempts.SingleOrDefaultAsync(x => x.Id == id, ct);
    if (attempt is null) return Results.NotFound();
    var answers = JsonSerializer.Deserialize<List<AttemptAnswerRequest>>(attempt.AnswerDetails, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
    if (request.Index < 0 || request.Index >= answers.Count || !answers[request.Index].NeedsReview)
        return Results.BadRequest(new { message = "Ответ не ожидает проверки." });
    answers[request.Index] = answers[request.Index] with { IsCorrect = request.IsCorrect, NeedsReview = false };
    attempt.CorrectAnswers = answers.Count(x => x.IsCorrect);
    attempt.AnswerDetails = JsonSerializer.Serialize(answers, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    await db.SaveChangesAsync(ct);
    return Results.Ok(new { message = "Ответ проверен." });
}).RequireAuthorization("Teacher");

app.MapGet("/api/teacher/students/{studentId}/attempts", async (string studentId, AppDbContext db, CancellationToken ct) =>
{
    if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { message = "Некорректный идентификатор обучающегося" });
    if (!await db.Users.AnyAsync(user => user.Id == id && user.Role == "student", ct)) return Results.NotFound(new { message = "Обучающийся не найден" });
    var attempts = await db.Attempts.AsNoTracking().Where(attempt => attempt.StudentId == id)
        .OrderByDescending(attempt => attempt.CompletedAt).Take(500)
        .Select(x => new TeacherAttemptDto(x.Id, x.Student!.DisplayName, x.Student!.Login,
            x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails))
        .ToListAsync(ct);
    return Results.Ok(attempts);
}).RequireAuthorization("Teacher");

app.MapGet("/api/teacher/students", async (AppDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Users.AsNoTracking().Where(x => x.Role == "student").OrderByDescending(x => x.CreatedAt)
        .Select(x => new TeacherStudentDto(x.Id.ToString(), x.DisplayName, x.Login, x.CreatedAt,
            db.Attempts.Count(attempt => attempt.StudentId == x.Id)))
        .ToListAsync(ct))).RequireAuthorization("Teacher");

app.MapDelete("/api/teacher/students/{studentId}", async (string studentId, AppDbContext db, CancellationToken ct) =>
{
    if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { message = "Некорректный идентификатор студента" });
    var student = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == "student", ct);
    if (student is null) return Results.NotFound(new { message = "Студент не найден" });

    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    var deletedAttempts = await db.Attempts.Where(attempt => attempt.StudentId == id).ExecuteDeleteAsync(ct);
    db.Users.Remove(student);
    await db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    return Results.Ok(new { message = "Аккаунт и его попытки удалены", deletedAttempts });
}).RequireAuthorization("Teacher");

await SeedData.InitializeAsync(app);
await AuthSetup.InitializeAsync(app);
app.Run();

static string? ValidateNewTopic(UpdateTopicRequest request)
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

static string? ValidateQuestion(UpdateQuestionRequest q, int index)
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
    if (q.Type == "matching" && q.Options.Any(x => x.Split(" | ").Length != 2 || x.Split(" | ").Any(string.IsNullOrWhiteSpace)))
        return prefix + "запишите пары в формате Термин | Определение.";
    if (q.Type == "image" && string.IsNullOrWhiteSpace(q.ImageUrl)) return prefix + "загрузите изображение.";
    return null;
}

static UserDto ToUserDto(AppUser user) => new(user.Id.ToString(), user.DisplayName, user.Login, user.Role);
static Task SignIn(HttpContext http, AppUser user) => http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
    new ClaimsPrincipal(new ClaimsIdentity([
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.DisplayName),
        new Claim("login", user.Login), new Claim(ClaimTypes.Role, user.Role)
    ], CookieAuthenticationDefaults.AuthenticationScheme)));

record TopicDto(string Id, string Title, string Description, int QuestionCount);
record AdminTopicDto(string Id, string Title, string Description, int SortOrder, bool IsActive, List<AdminQuestionDto> Questions);
record AdminQuestionDto(string Type, string Text, string? Hint, string[] Options, int[] CorrectAnswers, string[] AcceptedTextAnswers, string Explanation, string? ImageUrl);
record UpdateTopicRequest(string Title, string? Description, int SortOrder, List<UpdateQuestionRequest>? Questions);
record UpdateQuestionRequest(string Type, string Text, string? Hint, string[]? Options, int[]? CorrectAnswers, string[]? AcceptedTextAnswers, string? Explanation, string? ImageUrl);
record QuestionDto(int Id, string Type, string Text, string? Hint, string[] Options, int[] CorrectAnswers, string[] AcceptedTextAnswers, string Explanation, string? ImageUrl);
record CreateAttemptRequest(string TopicId, int TotalQuestions, int CorrectAnswers, string FeedbackMode, int? MemoryFacesCorrect, int? MemoryPlatesCorrect, List<AttemptAnswerRequest>? Answers);
record AttemptAnswerRequest(string Question, string YourAnswer, string CorrectAnswer, bool IsCorrect, bool NeedsReview = false);
record ReviewAnswerRequest(int Index, bool IsCorrect);
record AttemptDto(int Id, string TopicId, int TotalQuestions, int CorrectAnswers, string FeedbackMode, DateTimeOffset CompletedAt, int? MemoryFacesCorrect, int? MemoryPlatesCorrect);
record RegisterRequest(string DisplayName, string Login, string Password);
record LoginRequest(string Login, string Password);
record MobileRefreshRequest(string RefreshToken);
record MemoryPlateRequest(string Value);
record UserDto(string Id, string DisplayName, string Login, string Role);
record TeacherAttemptDto(int Id, string StudentName, string StudentLogin, string TopicTitle, string TopicId, int TotalQuestions, int CorrectAnswers, string FeedbackMode, DateTimeOffset CompletedAt, int? MemoryFacesCorrect, int? MemoryPlatesCorrect, string AnswerDetails);
record TeacherStudentDto(string Id, string DisplayName, string Login, DateTimeOffset RegisteredAt, int AttemptCount);
record ImportManifest(ImportTopic? Topic, List<ImportQuestion>? Questions, ImportMemory? Memory);
record ImportTopic(string? Id, string? Title, string? Description, int SortOrder = 0);
record ImportQuestion(string Type, string Text, string? Hint, string[]? Options, int[]? CorrectAnswers, string[]? AcceptedTextAnswers, string? Explanation, string? Image);
record ImportMemory(List<ImportFace>? Faces, List<ImportPlate>? Plates);
record ImportFace(string? Id, string? Image);
record ImportPlate(string? Id, string? Value);
