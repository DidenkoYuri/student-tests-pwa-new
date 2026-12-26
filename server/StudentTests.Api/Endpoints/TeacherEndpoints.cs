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
        routes.MapGet("/api/teacher/attempts", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, user, ct);
            var viewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var showTiming = await db.Users.AnyAsync(u => u.Id == viewerId && u.Role == "teacher", ct);
            return Results.Ok(await db.Attempts.AsNoTracking().Where(x => x.StudentId.HasValue && students.Contains(x.StudentId.Value)).OrderByDescending(x => x.CompletedAt).Take(500)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student == null ? "Без профиля" : x.Student.DisplayName, x.Student == null ? "" : x.Student.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, showTiming ? x.CompletedAt : new DateTimeOffset(x.CompletedAt.Year, x.CompletedAt.Month, 1, 0, 0, 0, TimeSpan.Zero), x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails,
                    showTiming ? x.StartedAt : null,
                    showTiming && x.StartedAt.HasValue ? (x.CompletedAt - x.StartedAt.Value).TotalSeconds : null))
                .ToListAsync(ct));
        }).RequireAuthorization("Supervisor");

        routes.MapGet("/api/teacher/review-queue", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, user, ct);
            var viewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var showTiming = await db.Users.AnyAsync(u => u.Id == viewerId && u.Role == "teacher", ct);
            return Results.Ok(await db.Attempts.AsNoTracking().Where(x => x.StudentId.HasValue && students.Contains(x.StudentId.Value))
                .Where(x => EF.Functions.JsonContains(x.AnswerDetails, "[{\"needsReview\":true}]"))
                .OrderBy(x => x.CompletedAt)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student == null ? "Без профиля" : x.Student.DisplayName, x.Student == null ? "" : x.Student.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, showTiming ? x.CompletedAt : new DateTimeOffset(x.CompletedAt.Year, x.CompletedAt.Month, 1, 0, 0, 0, TimeSpan.Zero), x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails,
                    showTiming ? x.StartedAt : null,
                    showTiming && x.StartedAt.HasValue ? (x.CompletedAt - x.StartedAt.Value).TotalSeconds : null))
                .ToListAsync(ct));
        }).RequireAuthorization("Supervisor").WithSummary("Работы, ожидающие ручной проверки")
                .Produces<TeacherAttemptDto[]>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapDelete("/api/teacher/attempts/{id:int}", async (int id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, user, ct);
            var deleted = await db.Attempts.Where(x => x.Id == id && x.StudentId.HasValue && students.Contains(x.StudentId.Value)).ExecuteDeleteAsync(ct);
            if (deleted == 0) return Results.NotFound(new { code = "not_found", message = "Попытка не найдена" });
            return Results.NoContent();
        }).RequireAuthorization("Supervisor").WithSummary("Удаление результата попытки")
            .Produces(204).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapPost("/api/teacher/attempts/{id:int}/review", async (int id, ReviewAnswerRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, user, ct);
            var attempt = await db.Attempts.SingleOrDefaultAsync(x => x.Id == id && x.StudentId.HasValue && students.Contains(x.StudentId.Value), ct);
            if (attempt is null) return Results.NotFound();
            var answers = JsonSerializer.Deserialize<List<AttemptAnswerRequest>>(attempt.AnswerDetails, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
            if (request.Index < 0 || request.Index >= answers.Count || !answers[request.Index].NeedsReview)
                return Results.BadRequest(new { code = "invalid_request", message = "Ответ не ожидает проверки." });
            answers[request.Index] = answers[request.Index] with { IsCorrect = request.IsCorrect, NeedsReview = false };
            attempt.CorrectAnswers = answers.Count(x => x.IsCorrect);
            attempt.AnswerDetails = JsonSerializer.Serialize(answers, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { message = "Ответ проверен." });
        }).RequireAuthorization("Supervisor").WithSummary("Оценка ответа").Produces<MessageInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/teacher/students/{studentId}/attempts", async (string studentId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { code = "invalid_request", message = "Некорректный идентификатор обучающегося" });
            if (!(await AccessHierarchy.Students(db, user, ct)).Contains(id)) return Results.NotFound();
            if (!await db.Users.AnyAsync(user => user.Id == id && user.Role == "student", ct)) return Results.NotFound(new { code = "not_found", message = "Обучающийся не найден" });
            var viewerId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var showTiming = await db.Users.AnyAsync(u => u.Id == viewerId && u.Role == "teacher", ct);
            var attempts = await db.Attempts.AsNoTracking().Where(attempt => attempt.StudentId == id)
                .OrderByDescending(attempt => attempt.CompletedAt).Take(500)
                .Select(x => new TeacherAttemptDto(x.Id, x.Student!.DisplayName, x.Student!.Login,
                    x.Topic == null ? "Проверка памяти" : x.Topic.Title, x.TopicId, x.TotalQuestions, x.CorrectAnswers, x.FeedbackMode, showTiming ? x.CompletedAt : new DateTimeOffset(x.CompletedAt.Year, x.CompletedAt.Month, 1, 0, 0, 0, TimeSpan.Zero), x.MemoryFacesCorrect, x.MemoryPlatesCorrect, x.AnswerDetails,
                    showTiming ? x.StartedAt : null,
                    showTiming && x.StartedAt.HasValue ? (x.CompletedAt - x.StartedAt.Value).TotalSeconds : null))
                .ToListAsync(ct);
            return Results.Ok(attempts);
        }).RequireAuthorization("Supervisor").WithSummary("История студента").Produces<TeacherAttemptDto[]>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/teacher/students", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var students = await AccessHierarchy.Students(db, user, ct);
            return Results.Ok(await db.Database.SqlQueryRaw<TeacherStudentDto>("""
                SELECT u."Id"::text AS "Id", u."DisplayName", u."Login", u."CreatedAt" AS "RegisteredAt",
                       (SELECT count(*)::int FROM "Attempts" a WHERE a."StudentId"=u."Id") AS "AttemptCount",
                       g.id AS "GroupId", g.name AS "GroupName"
                FROM "Users" u LEFT JOIN study_groups g ON u."StudyGroupId"=g.id
                WHERE u."Role"='student' ORDER BY g.name NULLS LAST, g.id, u."DisplayName", u."Login"
                """).ToListAsync(ct).ContinueWith(t => t.Result.Where(s => Guid.TryParse(s.Id, out var id) && students.Contains(id)).ToList(), ct));
        }).RequireAuthorization("Supervisor");

        routes.MapPut("/api/teacher/students/{studentId:guid}/group", async (Guid studentId, StudentGroupRequest request, AppDbContext db, CancellationToken ct) =>
        {
            var student = await db.Users.SingleOrDefaultAsync(u => u.Id == studentId && u.Role == "student", ct);
            if (student is null) return Results.NotFound(new { message = "Студент не найден." });
            if (request.GroupId is Guid groupId &&
                !(await db.Database.SqlQuery<Guid>($"""SELECT id AS "Value" FROM study_groups WHERE id={groupId}""").ToListAsync(ct)).Contains(groupId))
                return Results.NotFound(new { message = "Учебная группа не найдена." });
            student.StudyGroupId = request.GroupId;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { student.Id, student.StudyGroupId });
        }).RequireAuthorization("Teacher").WithSummary("Назначить или изменить группу студента");

        routes.MapDelete("/api/teacher/students/{studentId}", async (string studentId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!Guid.TryParse(studentId, out var id)) return Results.BadRequest(new { code = "invalid_request", message = "Некорректный идентификатор студента" });
            if (!(await AccessHierarchy.Students(db, user, ct)).Contains(id)) return Results.NotFound();
            var student = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == "student", ct);
            if (student is null) return Results.NotFound(new { code = "not_found", message = "Студент не найден" });

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var deletedAttempts = await db.Attempts.Where(attempt => attempt.StudentId == id).ExecuteDeleteAsync(ct);
            db.Users.Remove(student);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(new { message = "Аккаунт и его попытки удалены", deletedAttempts });
        }).RequireAuthorization("Supervisor").WithSummary("Удаление студента").Produces<DeletedStudentInfo>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);
    }
}

public sealed record StudentGroupRequest(Guid? GroupId);
