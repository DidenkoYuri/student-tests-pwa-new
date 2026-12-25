using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public sealed record CreateHead(string Login, string DisplayName, string Password, string Role);
public sealed record HeadGroups(Guid[] GroupIds);
public sealed record HeadRow(Guid Id, string Login, string DisplayName, string Role);

public static class AccessHierarchy
{
    public static Task Initialize(AppDbContext db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS head_groups (
          head_id uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
          group_id uuid NOT NULL REFERENCES study_groups(id) ON DELETE CASCADE,
          PRIMARY KEY(head_id, group_id)
        );
        """);

    public static async Task<Guid[]> Groups(AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var id = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        // Read the current role from the database so changes take effect for existing sessions.
        var role = await db.Users.Where(u => u.Id == id).Select(u => u.Role).SingleOrDefaultAsync(ct);
        if (role == "teacher")
            return await db.Database.SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM study_groups").ToArrayAsync(ct);
        if (role is not ("faculty_head" or "group_head")) return [];
        return await db.Database.SqlQuery<Guid>($"""
            SELECT group_id AS "Value" FROM head_groups WHERE head_id={id}
            """).ToArrayAsync(ct);
    }

    public static async Task<Guid[]> Students(AppDbContext db, ClaimsPrincipal user, CancellationToken ct)
    {
        var groups = await Groups(db, user, ct);
        var id = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var role = await db.Users.Where(u => u.Id == id).Select(u => u.Role).SingleOrDefaultAsync(ct);
        return await db.Users.Where(u => u.Role == "student" &&
            (role == "teacher" || (u.StudyGroupId.HasValue && groups.Contains(u.StudyGroupId.Value))))
            .Select(u => u.Id).ToArrayAsync(ct);
    }

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/teacher/heads").RequireAuthorization("Teacher");
        routes.MapGet("", async (AppDbContext db, CancellationToken ct) =>
        {
            var heads = await db.Users.Where(u => u.Role == "faculty_head" || u.Role == "group_head")
                .OrderBy(u => u.DisplayName).Select(u => new HeadRow(u.Id, u.Login, u.DisplayName, u.Role)).ToListAsync(ct);
            var links = await db.Database.SqlQueryRaw<HeadLink>("SELECT head_id AS \"HeadId\", group_id AS \"GroupId\" FROM head_groups").ToListAsync(ct);
            return Results.Ok(heads.Select(h => new { h.Id, h.Login, h.DisplayName, h.Role, GroupIds = links.Where(l => l.HeadId == h.Id).Select(l => l.GroupId) }));
        });
        routes.MapPost("", async (CreateHead request, AppDbContext db, CancellationToken ct) =>
        {
            var login = (request.Login ?? "").Trim().ToLowerInvariant();
            var name = (request.DisplayName ?? "").Trim();
            if (request.Role is not ("faculty_head" or "group_head") || login.Length is < 3 or > 80 ||
                name.Length is < 1 or > 120 || request.Password is null || request.Password.Length is < 8 or > 128)
                return Results.BadRequest(new { message = "Проверьте роль, имя, логин и пароль (от 8 символов)." });
            if (await db.Users.AnyAsync(u => u.Login == login || u.Email == login, ct))
                return Results.Conflict(new { message = "Логин занят." });
            var head = new AppUser { Id = Guid.NewGuid(), Login = login, Email = login, DisplayName = name,
                Role = request.Role, CreatedAt = DateTimeOffset.UtcNow };
            head.PasswordHash = new PasswordHasher<AppUser>().HashPassword(head, request.Password);
            db.Users.Add(head);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new HeadRow(head.Id, login, name, head.Role));
        });
        routes.MapDelete("/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var deleted = await db.Users.Where(u => u.Id == id && (u.Role == "faculty_head" || u.Role == "group_head"))
                .ExecuteDeleteAsync(ct);
            return deleted == 1 ? Results.NoContent() : Results.NotFound();
        }).WithSummary("Удалить аккаунт руководителя и его назначения групп");
        routes.MapPut("/{id:guid}/groups", async (Guid id, HeadGroups request, AppDbContext db, CancellationToken ct) =>
        {
            var head = await db.Users.SingleOrDefaultAsync(u => u.Id == id && (u.Role == "faculty_head" || u.Role == "group_head"), ct);
            if (head == null) return Results.NotFound();
            var ids = (request.GroupIds ?? []).Distinct().ToArray();
            if (head.Role == "group_head" && ids.Length > 1) return Results.BadRequest(new { message = "Руководителю группы назначается одна группа." });
            var valid = await db.Database.SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM study_groups").ToListAsync(ct);
            if (ids.Except(valid).Any()) return Results.BadRequest();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (head.Role == "group_head")
            {
                var occupied = await db.Database.SqlQuery<Guid>($"""
                    SELECT h.group_id AS "Value" FROM head_groups h JOIN "Users" u ON u."Id"=h.head_id
                    WHERE u."Role"='group_head' AND h.head_id<>{id} AND h.group_id=ANY({ids})
                    """).ToListAsync(ct);
                if (occupied.Count > 0) return Results.Conflict(new { message = "У группы уже есть руководитель. Сначала снимите прежнее назначение." });
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM head_groups WHERE head_id={id}", ct);
            foreach (var group in ids)
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO head_groups(head_id,group_id) VALUES ({id},{group})", ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });
    }
    public sealed record HeadLink(Guid HeadId, Guid GroupId);
}
