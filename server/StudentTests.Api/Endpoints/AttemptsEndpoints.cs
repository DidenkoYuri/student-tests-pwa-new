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

            var payloadHash = request.ClientAttemptId.HasValue
                ? Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request))) : null;
            async Task<IResult?> Replay()
            {
                if (!request.ClientAttemptId.HasValue) return null;
                var existing = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(x =>
                    x.StudentId == studentId && x.ClientAttemptId == request.ClientAttemptId, ct);
                if (existing == null) return null;
                return existing.PayloadHash == payloadHash ? Results.Ok(ToAttemptDto(existing)) :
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
            if (!facesOnly && !await db.Topics.AnyAsync(x => x.Id == request.TopicId, ct))
                return Results.NotFound(new { code = "topic_not_found", message = "Тема не найдена" });
            var attempt = new Attempt
            {
                TopicId = request.TopicId,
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
            return Results.Created((string?)null, ToAttemptDto(attempt));
        }).RequireAuthorization().Produces<AttemptDto>(201).Produces<AttemptDto>(200).WithSummary("Сохранение попытки").Produces<AttemptDto>(201).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(409).Produces<ApiError>(500);

        routes.MapGet("/api/attempts", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (!http.User.IsInRole("student")) return Results.Forbid();
            var studentId = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return Results.Ok(await db.Attempts.AsNoTracking().Where(x => x.StudentId == studentId).OrderByDescending(x => x.CompletedAt).Take(100)
                .Select(x => new AttemptDto(x.Id, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.ClientAttemptId, x.TopicId == null ? "memory_faces" : "topic"))
                .ToListAsync(ct));
        }).RequireAuthorization().WithSummary("Последние 100 попыток студента").Produces<AttemptDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);
    }

    internal static AttemptDto ToAttemptDto(Attempt a) => new(a.Id, a.TopicId, a.TotalQuestions, a.CorrectAnswers, a.FeedbackMode, a.CompletedAt, a.MemoryFacesCorrect, a.MemoryPlatesCorrect, a.ClientAttemptId, a.TopicId == null ? "memory_faces" : "topic");

}
