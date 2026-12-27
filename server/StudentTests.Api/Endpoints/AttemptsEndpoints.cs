using Microsoft.AspNetCore.DataProtection;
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

internal static class AttemptsEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Результаты");
        routes.MapPost("/api/attempts", async (CreateAttemptRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var studentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            if (!await StudentAccess.HasGroup(db, studentId, ct))
            {
                if (!request.SecureSessionId.HasValue || !await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM assignment_sessions s JOIN test_assignments a ON a.id=s.assignment_id
                        WHERE s.id={request.SecureSessionId.Value} AND s.student_id={studentId} AND a.student_id={studentId}) AS "Value"
                    """).SingleAsync(ct)) return Results.Forbid();
            }
            var facesOnly = request.AttemptType is "memory" or "memory_faces" or "memory_plates";
            if (request.ClientAttemptId is null || request.ClientAttemptId == Guid.Empty)
                return Results.BadRequest(new { code = "client_attempt_id_required", message = "Укажите clientAttemptId для сохранения попытки." });
            if (request.AttemptType is not ("topic" or "memory" or "memory_faces" or "memory_plates") ||
                request.FeedbackMode is not ("each" or "end") || request.TotalQuestions < 1 ||
                request.CorrectAnswers < 0 || request.CorrectAnswers > request.TotalQuestions ||
                request.MemoryFacesCorrect is < 0 || request.MemoryPlatesCorrect is < 0 ||
                (facesOnly && (request.TopicId != null ||
                    (request.AttemptType == "memory_plates" ? request.MemoryFacesCorrect != null || request.MemoryPlatesCorrect == null :
                     request.MemoryFacesCorrect == null || (request.AttemptType == "memory_faces" && request.MemoryPlatesCorrect != null) ||
                     (request.AttemptType == "memory" && request.MemoryPlatesCorrect == null)) ||
                    request.MemoryFacesCorrect > 5 || request.MemoryPlatesCorrect > 5 ||
                    request.CorrectAnswers != (request.MemoryFacesCorrect ?? 0) + (request.MemoryPlatesCorrect ?? 0) ||
                    request.TotalQuestions != (request.MemoryFacesCorrect.HasValue && request.MemoryPlatesCorrect.HasValue ? 10 : 5) || request.Answers is { Count: > 0 })) ||
                (!facesOnly && (string.IsNullOrWhiteSpace(request.TopicId) || request.MemoryFacesCorrect > 5 || request.MemoryPlatesCorrect > 5)))
                return Results.BadRequest(new { code = "invalid_attempt", message = "Проверьте вид попытки, режим и баллы" });

            var scale = await AttemptScoring.Scale(db, ct);
            var payloadHash = request.ClientAttemptId.HasValue
                ? Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request))) : null;
            async Task<IResult?> Replay()
            {
                if (!request.ClientAttemptId.HasValue) return null;
                var existing = await db.Attempts.AsNoTracking().Include(x => x.Topic).SingleOrDefaultAsync(x =>
                    x.StudentId == studentId && x.ClientAttemptId == request.ClientAttemptId, ct);
                if (existing == null) return null;
                return existing.PayloadHash == payloadHash ? Results.Ok(ToAttemptDto(existing, scale)) :
                    Results.Conflict(new { code = "attempt_conflict", message = "Этот идентификатор уже использован для другого результата" });
            }
            async Task<IResult> CompleteReplay(IResult result)
            {
                if (result is IStatusCodeHttpResult { StatusCode: StatusCodes.Status200OK } && request.SecureSessionId.HasValue)
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE assignment_sessions SET finished=true WHERE id={request.SecureSessionId.Value} AND student_id={studentId}", ct);
                return result;
            }
            if (await Replay() is { } replay) return await CompleteReplay(replay);
            List<SecureQuiz.Detail>? secureDetails = null;
            if (!facesOnly)
            {
                if (!request.SecureSessionId.HasValue || request.ClientAttemptId != request.SecureSessionId)
                    return Results.BadRequest(new { code = "secure_session_required", message = "Начните тест заново в обновлённом приложении." });
                secureDetails = await SecureQuiz.ReadCompleted(db, request.SecureSessionId.Value, studentId, ct);
                if (secureDetails is null || secureDetails.Count != request.TotalQuestions) return Results.BadRequest(new { code = "invalid_session", message = "Попытка не завершена." });
            }
            var topicTitle = facesOnly ? "Память" : await db.Topics.Where(x => x.Id == request.TopicId).Select(x => x.Title).SingleOrDefaultAsync(ct);
            if (!facesOnly && topicTitle is null)
                return Results.NotFound(new { code = "topic_not_found", message = "Тема не найдена" });
            var attempt = new Attempt
            {
                TopicId = request.TopicId,
                AttemptType = request.AttemptType,
                IncludesMemory = facesOnly || request.MemoryFacesCorrect.HasValue || request.MemoryPlatesCorrect.HasValue || request.IncludesMemory == true,
                StartedAt = !facesOnly && request.SecureSessionId.HasValue
                    ? await SecureQuiz.StartedAt(db, request.SecureSessionId.Value, studentId, ct)
                    : request.StartedAt is { } start && start <= DateTimeOffset.UtcNow && start >= DateTimeOffset.UtcNow.AddDays(-1) ? start : null,
                TotalQuestions = request.TotalQuestions,
                CorrectAnswers = secureDetails?.Count(d => d.IsCorrect) ?? request.CorrectAnswers,
                FeedbackMode = request.FeedbackMode,
                CompletedAt = DateTimeOffset.UtcNow,
                StudentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!),
                MemoryFacesCorrect = request.MemoryFacesCorrect,
                MemoryPlatesCorrect = request.MemoryPlatesCorrect,
                AnswerDetails = secureDetails is not null
                    ? JsonSerializer.Serialize(secureDetails, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                    : JsonSerializer.Serialize(request.Answers ?? [], new JsonSerializerOptions(JsonSerializerDefaults.Web))
            };
            attempt.ClientAttemptId = request.ClientAttemptId;
            attempt.PayloadHash = payloadHash;
            db.Attempts.Add(attempt);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: "23505", ConstraintName: "IX_Attempts_StudentId_ClientAttemptId" })
            {
                if (await Replay() is { } concurrentReplay) return await CompleteReplay(concurrentReplay);
                throw;
            }
            if (request.SecureSessionId.HasValue)
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE assignment_sessions SET finished=true WHERE id={request.SecureSessionId.Value} AND student_id={studentId}", ct);
            return Results.Created((string?)null, ToAttemptDto(attempt, scale, topicTitle: topicTitle));
        }).RequireAuthorization().Produces<AttemptDto>(201).Produces<AttemptDto>(200).WithSummary("Сохранение попытки").Produces<AttemptDto>(201).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(409).Produces<ApiError>(500);

        routes.MapGet("/api/attempts", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var studentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var scale = await AttemptScoring.Scale(db, ct);
            var allowed = await AttemptScoring.CanViewAnswers(db, studentId, ct);
            var attempts = await db.Attempts.AsNoTracking().Include(x => x.Topic).Where(x => x.StudentId == studentId)
                .OrderByDescending(x => x.CompletedAt).Take(100).ToListAsync(ct);
            return Results.Ok(attempts.Select(a => ToAttemptDto(a, scale, allowed)));
        }).RequireAuthorization().WithSummary("Последние 100 попыток студента").Produces<AttemptDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);
    }

    internal static AttemptDto ToAttemptDto(Attempt a, GradeScaleValues? scale = null, bool showAnswers = false, string? topicTitle = null)
    {
        scale ??= new GradeScaleValues(50, 70, 90);
        var type = a.AttemptType ?? (a.TopicId != null ? "topic" :
            a.MemoryFacesCorrect.HasValue && a.MemoryPlatesCorrect.HasValue ? "memory" :
            a.MemoryPlatesCorrect.HasValue ? "memory_plates" : "memory_faces");
        var memory = a.IncludesMemory ?? (type != "topic" || a.MemoryFacesCorrect.HasValue || a.MemoryPlatesCorrect.HasValue);
        var percent = AttemptScoring.Percent(a.CorrectAnswers, a.TotalQuestions);
        int? memoryPercent = memory && (a.MemoryFacesCorrect.HasValue || a.MemoryPlatesCorrect.HasValue)
            ? AttemptScoring.Percent((a.MemoryFacesCorrect ?? 0) + (a.MemoryPlatesCorrect ?? 0),
                (a.MemoryFacesCorrect.HasValue ? 5 : 0) + (a.MemoryPlatesCorrect.HasValue ? 5 : 0)) : null;
        using var doc = JsonDocument.Parse(a.AnswerDetails);
        JsonElement? details = doc.RootElement.Clone();
        if (!showAnswers && details.Value.ValueKind == JsonValueKind.Array)
        {
            var safe = details.Value.EnumerateArray().Select(e => {
                if (e.ValueKind != JsonValueKind.Object) return e.Clone();
                var fields = e.EnumerateObject().Where(p => p.Name is "question" or "yourAnswer" or "isCorrect" or "needsReview");
                return JsonSerializer.SerializeToElement(fields.ToDictionary(p => p.Name, p => p.Value.Clone()));
            }).ToArray();
            details = JsonSerializer.SerializeToElement(safe);
        }
        return new(a.Id, a.TopicId, topicTitle ?? a.Topic?.Title ?? (type != "topic" ? "Память" : null), a.TotalQuestions, a.CorrectAnswers, a.FeedbackMode, a.CompletedAt,
            a.MemoryFacesCorrect, a.MemoryPlatesCorrect, a.ClientAttemptId, type, memory, a.StartedAt,
            a.StartedAt.HasValue ? Math.Max(0, (a.CompletedAt - a.StartedAt.Value).TotalSeconds) : null,
            percent, AttemptScoring.Grade(percent, scale), memoryPercent,
            memoryPercent.HasValue ? AttemptScoring.Grade(memoryPercent.Value, scale) : null, details);
    }
}

internal static class AttemptScoring
{
    internal static int Percent(int correct, int total) => total <= 0 ? 0 : (int)Math.Round(100.0 * correct / total, MidpointRounding.AwayFromZero);
    internal static int Grade(int percent, GradeScaleValues s) => percent >= s.Grade5 ? 5 : percent >= s.Grade4 ? 4 : percent >= s.Grade3 ? 3 : 2;
    internal static Task<GradeScaleValues> Scale(AppDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<GradeScaleValues>("SELECT grade3 AS \"Grade3\", grade4 AS \"Grade4\", grade5 AS \"Grade5\" FROM grade_scale WHERE id=1").SingleAsync(ct);
    internal static Task<bool> CanViewAnswers(AppDbContext db, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<bool>($"""
            SELECT COALESCE((SELECT allowed FROM student_answer_visibility WHERE student_id={id}),
                (SELECT allowed FROM answer_visibility WHERE id=1)) AS "Value"
            """).SingleAsync(ct);
}

internal static class StudentAccess
{
    internal static Task<bool> HasGroup(AppDbContext db, Guid id, CancellationToken ct) =>
        db.Users.AnyAsync(u => u.Id == id && u.StudyGroupId != null, ct);
    internal static async Task<bool> CanReadCatalog(HttpContext http, AppDbContext db, CancellationToken ct) =>
        !http.User.IsInRole("student") || (Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && await HasGroup(db, id, ct));
}
