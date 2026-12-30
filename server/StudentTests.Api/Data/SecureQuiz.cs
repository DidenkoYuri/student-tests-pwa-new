using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public sealed record StartSecureQuiz(int? Count);
public sealed record FinishSecureQuiz(Guid SessionId, List<JsonElement> Answers);
public sealed record PublicQuizQuestion(string Type, string Text, string? Hint, string? ImageUrl, string[] Options, string[]? Definitions, int GapCount);
public sealed record AssignedQuizResponse(Guid SessionId, IEnumerable<PublicQuizQuestion> Questions, List<JsonElement> Answers, DateTimeOffset? Deadline);
public sealed record QuizAnswerResult(bool IsCorrect, bool NeedsReview);
public sealed record QuizFinishResponse(int Correct, IEnumerable<QuizAnswerResult> Answers);

public static class SecureQuiz
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static async Task Initialize(AppDbContext db) => await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS secure_quiz_sessions (
            id uuid PRIMARY KEY, student_id uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
            payload text NOT NULL, result text NULL, created_at timestamptz NOT NULL DEFAULT now()
        );
        """);

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/secure-quiz").RequireAuthorization().WithTags("Тестирование");
        routes.MapPost("/{topicId}/start", async (string topicId, StartSecureQuiz request, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            if (request.Count is <= 0) return Results.BadRequest();
            var student = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return Results.Forbid(); // Student sessions are created through assigned tests.

        });
        routes.MapPost("/finish", async (FinishSecureQuiz request, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var student = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var row = await db.Database.SqlQuery<SecureRow>($"""
                SELECT payload AS "Payload", result AS "Result" FROM secure_quiz_sessions
                WHERE id={request.SessionId} AND student_id={student} FOR UPDATE
                """).ToListAsync(ct);
            if (row.Count == 0) return Results.NotFound();
            var assigned = await db.Database.SqlQuery<AssignmentFinishRow>($"""
                SELECT paused AS "Paused", finished AS "Finished", deadline AS "Deadline", answers AS "Answers"
                FROM assignment_sessions WHERE id={request.SessionId} FOR UPDATE
                """).ToListAsync(ct);
            if (await db.Database.SqlQuery<bool>($"""
                SELECT EXISTS(SELECT 1 FROM assignment_sessions WHERE id={request.SessionId} AND consumed) AS "Value"
                """).SingleAsync(ct))
                return Results.Conflict(new { message = "Время попытки истекло." });
            if (assigned.Count > 0 && !assigned[0].Finished)
            {
                if (assigned[0].Paused || assigned[0].Deadline <= DateTimeOffset.UtcNow)
                    return Results.Conflict(new { message = "Время вышло или попытка приостановлена." });
                var saved = JsonSerializer.Deserialize<List<JsonElement>>(assigned[0].Answers, Json) ?? [];
                if (saved.Count != JsonSerializer.Deserialize<List<SecureQuestion>>(row[0].Payload, Json)!.Count)
                    return Results.BadRequest(new { message = "Сначала сохраните все ответы." });
                request = request with { Answers = saved };
            }
            var questions = JsonSerializer.Deserialize<List<SecureQuestion>>(row[0].Payload, Json)!;
            if (request.Answers is null || request.Answers.Count != questions.Count) return Results.BadRequest();
            var details = row[0].Result is not null
                ? JsonSerializer.Deserialize<List<Detail>>(row[0].Result!, Json)!
                : questions.Select((q, i) => Grade(q, request.Answers[i])).ToList();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE secure_quiz_sessions SET result={JsonSerializer.Serialize(details, Json)} WHERE id={request.SessionId}", ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new QuizFinishResponse(details.Count(d => d.IsCorrect),
                details.Select(d => new QuizAnswerResult(d.IsCorrect, d.NeedsReview))));
        }).Produces<QuizFinishResponse>(200).Produces(400).Produces(401).Produces(403).Produces(404).Produces(409);
        routes.MapGet("/{id:guid}/review", async (Guid id, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var student = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var allowed = await db.Database.SqlQuery<bool>($"""
                SELECT COALESCE((SELECT allowed FROM student_answer_visibility WHERE student_id={student}),
                                (SELECT allowed FROM answer_visibility WHERE id=1)) AS "Value"
                """).SingleAsync(ct);
            if (!allowed) return Results.Forbid();
            var rows = await db.Database.SqlQuery<SecureRow>($"""
                SELECT payload AS "Payload", result AS "Result" FROM secure_quiz_sessions
                WHERE id={id} AND student_id={student}
                """).ToListAsync(ct);
            if (rows.Count == 0 || rows[0].Result is null) return Results.NotFound();
            return Results.Ok(JsonSerializer.Deserialize<List<Detail>>(rows[0].Result!, Json));
        });
    }

    internal static async Task<Guid?> CreateAssigned(AppDbContext db, string topicId, Guid student, int? count, CancellationToken ct)
    {
        var all = await db.Questions.AsNoTracking().Where(q => q.TopicId == topicId).ToListAsync(ct);
        var questions = all.OrderBy(_ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue))
            .Take(count ?? all.Count).Select(q =>
            {
                var order = Enumerable.Range(0, q.Options.Length).ToArray();
                if (q.Type is "order" or "matching") System.Security.Cryptography.RandomNumberGenerator.Shuffle<int>(order.AsSpan());
                return new SecureQuestion(q.Type, q.Text, q.Hint, q.Options, q.CorrectAnswers, q.AcceptedTextAnswers, q.Explanation, q.ImageUrl, order);
            }).ToList();
        if (questions.Count == 0) return null;
        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO secure_quiz_sessions(id,student_id,payload) VALUES ({id},{student},{JsonSerializer.Serialize(questions, Json)})", ct);
        return id;
    }

    internal static async Task<IResult> ResumeAssigned(AppDbContext db, Guid id, string answers, DateTimeOffset? deadline, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<SecureRow>($"""
            SELECT payload AS "Payload", result AS "Result" FROM secure_quiz_sessions WHERE id={id}
            """).ToListAsync(ct);
        if (rows.Count == 0) return Results.NotFound();
        var questions = JsonSerializer.Deserialize<List<SecureQuestion>>(rows[0].Payload, Json)!;
        return Results.Ok(new AssignedQuizResponse(id, questions.Select(PublicQuestion),
            JsonSerializer.Deserialize<List<JsonElement>>(answers, Json) ?? [], deadline));
    }
    private sealed record SecureRow(string Payload, string? Result);
    private sealed record SecureQuestion(string Type, string Text, string? Hint, string[] Options, int[] CorrectAnswers,
        string[] AcceptedTextAnswers, string Explanation, string? ImageUrl, int[] Order);
    internal sealed record Detail(string Question, string YourAnswer, string CorrectAnswer, bool IsCorrect, bool NeedsReview, string Explanation);

    internal static async Task<DateTimeOffset?> StartedAt(AppDbContext db, Guid id, Guid student, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT created_at AS "Value" FROM secure_quiz_sessions WHERE id={id} AND student_id={student}
            """).ToListAsync(ct);
        return rows.Count == 0 ? null : rows[0];
    }

    internal static async Task<List<Detail>?> ReadCompleted(AppDbContext db, Guid id, Guid student, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<SecureRow>($"""
            SELECT payload AS "Payload", result AS "Result" FROM secure_quiz_sessions WHERE id={id} AND student_id={student}
            """).ToListAsync(ct);
        return rows.Count == 0 || rows[0].Result is null ? null : JsonSerializer.Deserialize<List<Detail>>(rows[0].Result!, Json);
    }

    private static PublicQuizQuestion PublicQuestion(SecureQuestion q) => new(
        q.Type, q.Text, q.Hint, q.ImageUrl,
        q.Type == "matching" ? q.Options.Select(x => x.Split(" | ")[0]).ToArray() :
                  q.Type == "order" ? q.Order.Select(i => q.Options[i]).ToArray() : q.Options,
        q.Type == "matching" ? q.Order.Select(i => q.Options[i].Split(" | ")[1]).ToArray() : null,
        q.Type == "gaps" ? q.AcceptedTextAnswers.Length : 0);

    private static Detail Grade(SecureQuestion q, JsonElement value)
    {
        string Normalize(string s) => s.Trim().ToLowerInvariant().Replace('ё', 'е');
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
        var strings = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(x => x.ToString()).ToArray() : [];
        var indices = strings.Select(x => int.TryParse(x, out var n) ? n : -1).ToArray();
        bool correct = q.Type switch {
            "text" => q.AcceptedTextAnswers.Any(a => Normalize(a) == Normalize(text)),
            "gaps" => strings.Length == q.AcceptedTextAnswers.Length && strings.Select(Normalize).SequenceEqual(q.AcceptedTextAnswers.Select(Normalize)),
            "number" => double.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
                double.TryParse(q.AcceptedTextAnswers[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var target) &&
                Math.Abs(n - target) <= (q.AcceptedTextAnswers.Length > 1 ? double.Parse(q.AcceptedTextAnswers[1].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture) : 0),
            "order" => indices.Select(i => i >= 0 && i < q.Order.Length ? q.Order[i] : -1).SequenceEqual(Enumerable.Range(0, q.Order.Length)),
            "matching" => indices.Length == q.Options.Length && indices.Select(i => i >= 0 && i < q.Order.Length ? q.Order[i] : -1).SequenceEqual(Enumerable.Range(0, q.Options.Length)),
            "essay" => false,
            _ => indices.Length == q.CorrectAnswers.Length && indices.Distinct().Order().SequenceEqual(q.CorrectAnswers.Order())
        };
        var expected = q.Type is "text" or "gaps" or "number" ? string.Join("; ", q.AcceptedTextAnswers) :
            q.Type is "matching" or "order" ? string.Join("; ", q.Options) : q.Type == "essay" ? "Проверяет преподаватель" :
            string.Join(" · ", q.CorrectAnswers.Where(i => i >= 0 && i < q.Options.Length).Select(i => q.Options[i]));
        var given = value.ValueKind == JsonValueKind.Array ? string.Join("; ", strings) : text;
        return new(q.Text, given, expected, correct, q.Type == "essay" && text.Length > 0, q.Explanation);
    }
}


