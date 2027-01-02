using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Data;

internal static class AnalyticsEndpoints
{
    private sealed record GroupRow(Guid Id, string Name, Guid? FacultyId, string? FacultyName);
    private sealed record CoverageRow(Guid StudentId, int Assigned, int Completed);
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/teacher/analytics", async (int? days, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var period = days ?? 30;
            if (period is not (7 or 30 or 90)) return Results.BadRequest(new { message = "Выберите 7, 30 или 90 дней." });
            var groupIds = await AccessHierarchy.Groups(db, user, ct);
            var studentIds = await AccessHierarchy.Students(db, user, ct);
            var groups = (await db.Database.SqlQueryRaw<GroupRow>("""
                SELECT g.id AS "Id", g.name AS "Name", f.id AS "FacultyId", f.name AS "FacultyName"
                FROM study_groups g LEFT JOIN faculty_groups fg ON fg.group_id=g.id
                LEFT JOIN faculties f ON f.id=fg.faculty_id ORDER BY g.name
                """).ToListAsync(ct)).Where(g => groupIds.Contains(g.Id)).ToList();
            var students = await db.Users.AsNoTracking().Where(u => studentIds.Contains(u.Id))
                .Select(u => new { u.Id, u.DisplayName, u.StudyGroupId }).ToListAsync(ct);
            var since = DateTimeOffset.UtcNow.AddDays(-period);
            var coverage = (await db.Database.SqlQuery<CoverageRow>($"""
                SELECT u."Id" AS "StudentId", count(*)::int AS "Assigned",
                  count(*) FILTER (WHERE EXISTS(SELECT 1 FROM assignment_sessions s
                    WHERE s.assignment_id=a.id AND s.student_id=u."Id" AND s.finished)
                    OR EXISTS(SELECT 1 FROM memory_assignment_runs m
                    WHERE m.assignment_id=a.id AND m.student_id=u."Id" AND m.finished))::int AS "Completed"
                FROM "Users" u JOIN test_assignments a ON (a.group_id=u."StudyGroupId" OR a.student_id=u."Id")
                WHERE u."Id" = ANY({studentIds}) AND (a.starts_at IS NULL OR a.starts_at <= now())
                  AND (a.ends_at IS NULL OR a.ends_at > now()) GROUP BY u."Id"
                """).ToListAsync(ct));
            var attempts = await db.Attempts.AsNoTracking()
                .Where(a => a.StudentId.HasValue && studentIds.Contains(a.StudentId.Value) && a.CompletedAt >= since)
                .Select(a => new { a.StudentId, a.TopicId, TopicTitle = a.Topic == null ? null : a.Topic.Title,
                    a.TotalQuestions, a.CorrectAnswers, a.CompletedAt, a.MemoryFacesCorrect, a.MemoryPlatesCorrect })
                .ToListAsync(ct);
            // Supervisors receive month-level dates, consistent with the results journal.
            var viewer = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var exactDates = await db.Users.AnyAsync(u => u.Id == viewer && u.Role == "teacher", ct);
            return Results.Ok(new { groups, students, coverage, attempts = attempts.Select(a => new {
                a.StudentId, a.TopicId, a.TopicTitle, a.TotalQuestions, a.CorrectAnswers,
                completedAt = exactDates ? a.CompletedAt : new DateTimeOffset(a.CompletedAt.Year, a.CompletedAt.Month, 1, 0, 0, 0, TimeSpan.Zero),
                a.MemoryFacesCorrect, a.MemoryPlatesCorrect
            }) });
        }).RequireAuthorization("Supervisor").WithTags("Аналитика").WithSummary("Аналитика доступных подразделений");
    }
}
