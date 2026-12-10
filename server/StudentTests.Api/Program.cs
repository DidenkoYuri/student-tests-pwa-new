using Microsoft.EntityFrameworkCore;
using Npgsql;
using StudentTests.Api.Data;
using StudentTests.Api.Models;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? "Host=localhost;Port=5432;Database=student_tests;Username=student_tests;Password=student_tests_dev";

var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.EnableDynamicJson();
var dataSource = dataSourceBuilder.Build();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(dataSource));
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();
app.UseCors();

app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
{
    var databaseAvailable = await db.Database.CanConnectAsync(ct);
    return Results.Ok(new { status = "ok", database = databaseAvailable ? "connected" : "unavailable" });
});

app.MapGet("/api/topics", async (AppDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Topics.AsNoTracking().OrderBy(x => x.SortOrder)
        .Select(x => new TopicDto(x.Id, x.Title, x.Description, x.Questions.Count))
        .ToListAsync(ct)));

app.MapGet("/api/topics/{topicId}/questions", async (string topicId, int? count, AppDbContext db, CancellationToken ct) =>
{
    if (!await db.Topics.AnyAsync(x => x.Id == topicId, ct)) return Results.NotFound(new { message = "Тема не найдена" });
    var query = db.Questions.AsNoTracking().Where(x => x.TopicId == topicId).OrderBy(x => x.SortOrder);
    var questions = await query.Take(Math.Clamp(count ?? 100, 1, 100)).Select(x => new QuestionDto(
        x.Id, x.Type, x.Text, x.Hint, x.Options, x.CorrectAnswers, x.AcceptedTextAnswers, x.Explanation, x.ImageUrl)).ToListAsync(ct);
    return Results.Ok(questions);
});

app.MapPost("/api/attempts", async (CreateAttemptRequest request, AppDbContext db, CancellationToken ct) =>
{
    if (request.TotalQuestions < 1 || request.CorrectAnswers < 0 || request.CorrectAnswers > request.TotalQuestions)
        return Results.BadRequest(new { message = "Проверьте количество правильных ответов" });
    if (!await db.Topics.AnyAsync(x => x.Id == request.TopicId, ct)) return Results.NotFound(new { message = "Тема не найдена" });
    var attempt = new Attempt
    {
        TopicId = request.TopicId,
        TotalQuestions = request.TotalQuestions,
        CorrectAnswers = request.CorrectAnswers,
        FeedbackMode = request.FeedbackMode,
        CompletedAt = DateTimeOffset.UtcNow
    };
    db.Attempts.Add(attempt);
    await db.SaveChangesAsync(ct);
    return Results.Created($"/api/attempts/{attempt.Id}", new AttemptDto(attempt.Id, attempt.TopicId, attempt.TotalQuestions, attempt.CorrectAnswers, attempt.FeedbackMode, attempt.CompletedAt));
});

app.MapGet("/api/attempts", async (AppDbContext db, CancellationToken ct) =>
    Results.Ok(await db.Attempts.AsNoTracking().OrderByDescending(x => x.CompletedAt).Take(100)
        .Select(x => new AttemptDto(x.Id, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt))
        .ToListAsync(ct)));

await SeedData.InitializeAsync(app);
app.Run();

record TopicDto(string Id, string Title, string Description, int QuestionCount);
record QuestionDto(int Id, string Type, string Text, string? Hint, string[] Options, int[] CorrectAnswers, string[] AcceptedTextAnswers, string Explanation, string? ImageUrl);
record CreateAttemptRequest(string TopicId, int TotalQuestions, int CorrectAnswers, string FeedbackMode);
record AttemptDto(int Id, string TopicId, int TotalQuestions, int CorrectAnswers, string FeedbackMode, DateTimeOffset CompletedAt);
