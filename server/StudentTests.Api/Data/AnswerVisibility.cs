using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace StudentTests.Api.Data;

public sealed record GlobalAnswerVisibility(bool Allowed, bool ClearOverrides = false);
public sealed record StudentAnswerVisibility(bool? Allowed);

public static class AnswerVisibility
{
    public static async Task Initialize(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS answer_visibility (
                id integer PRIMARY KEY CHECK (id = 1), allowed boolean NOT NULL
            );
            INSERT INTO answer_visibility VALUES (1, false) ON CONFLICT DO NOTHING;
            CREATE TABLE IF NOT EXISTS student_answer_visibility (
                student_id uuid PRIMARY KEY REFERENCES "Users"("Id") ON DELETE CASCADE,
                allowed boolean NOT NULL
            );
            """);
    }

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/answer-visibility").WithTags("Просмотр ответов");
        routes.MapGet("", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var id = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var allowed = await db.Database.SqlQuery<bool>($"""
                SELECT COALESCE((SELECT allowed FROM student_answer_visibility WHERE student_id={id}),
                                (SELECT allowed FROM answer_visibility WHERE id=1)) AS "Value"
                """).SingleAsync(ct);
            return Results.Ok(new { allowed });
        }).RequireAuthorization();

        routes.MapGet("/settings", async (AppDbContext db, CancellationToken ct) =>
        {
            var global = await db.Database.SqlQueryRaw<bool>("SELECT allowed AS \"Value\" FROM answer_visibility WHERE id=1").SingleAsync(ct);
            var overrides = await db.Database.SqlQueryRaw<VisibilityOverride>(
                "SELECT student_id AS \"StudentId\", allowed AS \"Allowed\" FROM student_answer_visibility").ToListAsync(ct);
            return Results.Ok(new { allowed = global, overrides });
        }).RequireAuthorization("Teacher");

        routes.MapPut("/settings", async (GlobalAnswerVisibility request, AppDbContext db, CancellationToken ct) =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE answer_visibility SET allowed={request.Allowed} WHERE id=1", ct);
            if (request.ClearOverrides) await db.Database.ExecuteSqlRawAsync("DELETE FROM student_answer_visibility", ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { allowed = request.Allowed });
        }).RequireAuthorization("Teacher");

        routes.MapPut("/students/{id:guid}", async (Guid id, StudentAnswerVisibility request, AppDbContext db, CancellationToken ct) =>
        {
            if (!await db.Users.AnyAsync(x => x.Id == id && x.Role == "student", ct)) return Results.NotFound();
            if (request.Allowed is bool allowed)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO student_answer_visibility (student_id, allowed) VALUES ({id}, {allowed})
                    ON CONFLICT (student_id) DO UPDATE SET allowed=EXCLUDED.allowed
                    """, ct);
            else
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM student_answer_visibility WHERE student_id={id}", ct);
            return Results.Ok(new { request.Allowed });
        }).RequireAuthorization("Teacher");
    }
    private sealed record VisibilityOverride(Guid StudentId, bool Allowed);
}
