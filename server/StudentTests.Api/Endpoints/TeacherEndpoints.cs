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

internal static class TeacherEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Преподаватель");
        routes.MapGet("/api/teacher/attempts", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Attempts.AsNoTracking().OrderByDescending(x => x.CompletedAt).Take(500)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student == null ? "Без профиля" : x.Student.DisplayName, x.Student == null ? "" : x.Student.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails))
                .ToListAsync(ct))).RequireAuthorization("Teacher").WithSummary("Журнал преподавателя").Produces<TeacherAttemptDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapGet("/api/teacher/review-queue", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Attempts.AsNoTracking()
                .Where(x => EF.Functions.JsonContains(x.AnswerDetails, "[{\"needsReview\":true}]"))
                .OrderBy(x => x.CompletedAt)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student == null ? "Без профиля" : x.Student.DisplayName, x.Student == null ? "" : x.Student.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails))
                .ToListAsync(ct))).RequireAuthorization("Teacher").WithSummary("Работы, ожидающие ручной проверки")
                .Produces<TeacherAttemptDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapDelete("/api/teacher/attempts/{id:int}", async (int id, AppDbContext db, CancellationToken ct) =>
        {
            var deleted = await db.Attempts.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
            if (deleted == 0) return Results.NotFound(new { code = "not_found", message = "Попытка не найдена" });
            return Results.NoContent();
        }).RequireAuthorization("Teacher").WithSummary("Удаление результата попытки")
            .Produces(204).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapPost("/api/teacher/attempts/{id:int}/review", async (int id, ReviewAnswerRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var attempt = await db.Attempts.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (attempt is null) return Results.NotFound();
            var answers = JsonSerializer.Deserialize<List<AttemptAnswerRequest>>(attempt.AnswerDetails, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
            if (request.Index < 0 || request.Index >= answers.Count || !answers[request.Index].NeedsReview)
                return Results.BadRequest(new { code = "invalid_request", message = "Ответ не ожидает проверки." });
            answers[request.Index] = answers[request.Index] with { IsCorrect = request.IsCorrect, NeedsReview = false };
            attempt.CorrectAnswers = answers.Count(x => x.IsCorrect);
            attempt.AnswerDetails = JsonSerializer.Serialize(answers, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Ответ проверен." });
        }).RequireAuthorization("Teacher").WithSummary("Оценка ответа").Produces<MessageInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/teacher/students/{studentId}/attempts", async (string studentId, AppDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { code = "invalid_request", message = "Некорректный идентификатор обучающегося" });
            if (!await db.Users.AnyAsync(user => user.Id == id && user.Role == "student", ct)) return Results.NotFound(new { code = "not_found", message = "Обучающийся не найден" });
            var attempts = await db.Attempts.AsNoTracking().Where(attempt => attempt.StudentId == id)
                .OrderByDescending(attempt => attempt.CompletedAt).Take(500)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student!.DisplayName, x.Student!.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, x.CompletedAt, x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails))
                .ToListAsync(ct);
            return Results.Ok(attempts);
        }).RequireAuthorization("Teacher").WithSummary("История студента").Produces<TeacherAttemptDto[]>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/teacher/students", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Database.SqlQueryRaw<TeacherStudentDto>("""
                SELECT u."Id"::text AS "Id", u."DisplayName", u."Login", u."CreatedAt" AS "RegisteredAt",
                       (SELECT count(*)::int FROM "Attempts" a WHERE a."StudentId"=u."Id") AS "AttemptCount",
                       g.id AS "GroupId", g.name AS "GroupName"
                FROM "Users" u LEFT JOIN study_groups g ON u."StudyGroupId"=g.id
                WHERE u."Role"='student' ORDER BY g.name NULLS LAST, g.id, u."DisplayName", u."Login"
                """).ToListAsync(ct))).RequireAuthorization("Teacher").WithSummary("Список студентов").Produces<TeacherStudentDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapDelete("/api/teacher/students/{studentId}", async (string studentId, AppDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { code = "invalid_request", message = "Некорректный идентификатор студента" });
            var student = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == "student", ct);
            if (student is null) return Results.NotFound(new { code = "not_found", message = "Студент не найден" });

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var deletedAttempts = await db.Attempts.Where(attempt => attempt.StudentId == id).ExecuteDeleteAsync(ct);
            db.Users.Remove(student);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(new { message = "Аккаунт и его попытки удалены", deletedAttempts });
        }).RequireAuthorization("Teacher").WithSummary("Удаление студента").Produces<DeletedStudentInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);
    }
}
