using System.Security.Cryptography;
using System.Text;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.AspNetCore.DataProtection;

namespace StudentTests.Api.Data;

public sealed record GroupInvitation(string GroupName, string Code);
public sealed record GroupStatus(Guid Id, string GroupName, bool Active);
public sealed record GroupStudent(string Id, string DisplayName, string Login);
public sealed record RenameGroup(string Name);
public sealed record SetGroupCode(string Code);

public static class Invitations
{
    static string Digest(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())));

    public static Task Initialize(AppDbContext db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS study_groups (
            id uuid PRIMARY KEY, teacher_id uuid NOT NULL, name text NOT NULL,
            digest text UNIQUE, UNIQUE (teacher_id, name)
        );
        ALTER TABLE study_groups ADD COLUMN IF NOT EXISTS protected_code text;
        ALTER TABLE "Users" ADD COLUMN IF NOT EXISTS "StudyGroupId" uuid REFERENCES study_groups(id);
        """);

    public static async Task<Guid?> Resolve(AppDbContext db, string code, CancellationToken ct)
    {
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM study_groups WHERE digest={Digest(code)} FOR SHARE
            """).ToListAsync(ct);
        return ids.Count == 0 ? null : ids[0];
    }

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/teacher/invitations").WithTags("Учебные группы").RequireAuthorization("Supervisor");
        routes.MapPost("", async (GroupInvitation request, ClaimsPrincipal user, AppDbContext db, IDataProtectionProvider protection, CancellationToken ct) =>
        {
            var name = request.GroupName?.Trim();
            var code = request.Code?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 120 || string.IsNullOrEmpty(code) || code.Length > 64)
                return Results.BadRequest(new { message = "Укажите название группы и код длиной до 64 символов." });
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var encrypted = protection.CreateProtector("StudyGroupCodes.v1").Protect(code);
            try
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO study_groups(id,teacher_id,name,digest,protected_code) VALUES ({Guid.NewGuid()},{teacher},{name},{Digest(code)},{encrypted})
                    ON CONFLICT (teacher_id,name) DO UPDATE SET digest=EXCLUDED.digest, protected_code=EXCLUDED.protected_code
                    """, ct);
            }
            catch (PostgresException e) when (e.SqlState == "23505")
            {
                return Results.Conflict(new { message = "Код уже занят. Выберите другой." });
            }
            return Results.NoContent();
        }).RequireAuthorization("Teacher").WithSummary("Задать или заменить общий код учебной группы");
        routes.MapGet("", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var groups = await AccessHierarchy.Groups(db, user, ct);
            return (await db.Database.SqlQuery<GroupStatus>($"""
                SELECT id AS "Id", name AS "GroupName", digest IS NOT NULL AS "Active"
                FROM study_groups ORDER BY name
                """).ToListAsync(ct)).Where(g => groups.Contains(g.Id));
        }).WithSummary("Учебные группы преподавателя");
        routes.MapGet("/{id:guid}/students", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var groups = await AccessHierarchy.Groups(db, user, ct);
            if (!groups.Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var owned = await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM study_groups WHERE id={id}
                """).ToListAsync(ct);
            if (owned.Count == 0) return Results.NotFound();
            var students = await db.Database.SqlQuery<GroupStudent>($"""
                SELECT u."Id"::text AS "Id", u."DisplayName", u."Login"
                FROM "Users" u JOIN study_groups g ON u."StudyGroupId"=g.id
                WHERE g.id={id} AND u."Role"='student'
                ORDER BY u."DisplayName", u."Login"
                """).ToListAsync(ct);
            return Results.Ok(students);
        }).WithSummary("Студенты учебной группы");
        routes.MapPut("/{id:guid}/name", async (Guid id, RenameGroup request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 120) return Results.BadRequest(new { message = "Укажите название до 120 символов." });
            try
            {
                var count = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE study_groups SET name={name} WHERE id={id}", ct);
                return count == 0 ? Results.NotFound() : Results.NoContent();
            }
            catch (PostgresException e) when (e.SqlState == "23505") { return Results.Conflict(new { message = "Группа с таким названием уже существует." }); }
        }).RequireAuthorization("Teacher");
        routes.MapGet("/available-students", async (AppDbContext db, CancellationToken ct) =>
            await db.Database.SqlQuery<GroupStudent>($"""
                SELECT "Id"::text AS "Id", "DisplayName", "Login" FROM "Users"
                WHERE "Role"='student' AND "StudyGroupId" IS NULL ORDER BY "DisplayName", "Login"
                """).ToListAsync(ct)).RequireAuthorization("Teacher");
        routes.MapPut("/{id:guid}/students/{student:guid}", async (Guid id, Guid student, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "Users" SET "StudyGroupId"={id} WHERE "Id"={student} AND "Role"='student'
                AND "StudyGroupId" IS NULL AND EXISTS(SELECT 1 FROM study_groups WHERE id={id})
                """, ct);
            return count == 0 ? Results.Conflict(new { message = "Студент уже в группе или группа недоступна." }) : Results.NoContent();
        }).RequireAuthorization("Teacher");
        routes.MapDelete("/{id:guid}/students/{student:guid}", async (Guid id, Guid student, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE "Users" SET "StudyGroupId"=NULL WHERE "Id"={student} AND "Role"='student' AND "StudyGroupId"={id}
                AND EXISTS(SELECT 1 FROM study_groups WHERE id={id})
                """, ct);
            return count == 0 ? Results.NotFound() : Results.NoContent();
        }).RequireAuthorization("Teacher");
        routes.MapPut("/{id:guid}/code", async (Guid id, SetGroupCode request, ClaimsPrincipal user, AppDbContext db,
            IDataProtectionProvider protection, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var code = request.Code?.Trim();
            if (string.IsNullOrEmpty(code) || code.Length > 64)
                return Results.BadRequest(new { message = "Укажите код длиной до 64 символов." });
            try
            {
                var encrypted = protection.CreateProtector("StudyGroupCodes.v1").Protect(code);
                var count = await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE study_groups SET digest={Digest(code)}, protected_code={encrypted} WHERE id={id}", ct);
                return count == 0 ? Results.NotFound() : Results.NoContent();
            }
            catch (PostgresException e) when (e.SqlState == "23505")
            { return Results.Conflict(new { message = "Код уже занят. Выберите другой." }); }
        }).RequireAuthorization("Teacher");
        routes.MapGet("/{id:guid}/code", async (Guid id, ClaimsPrincipal user, AppDbContext db,
            IDataProtectionProvider protection, HttpResponse response, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var values = await db.Database.SqlQuery<string>($"""
                SELECT protected_code AS "Value" FROM study_groups
                WHERE id={id} AND protected_code IS NOT NULL
                """).ToListAsync(ct);
            if (values.Count == 0) return Results.NotFound(new { message = "Код недоступен. Задайте новый код группы." });
            response.Headers.CacheControl = "no-store";
            try { return Results.Ok(new { code = protection.CreateProtector("StudyGroupCodes.v1").Unprotect(values[0]) }); }
            catch (CryptographicException) { return Results.Conflict(new { message = "Ключ изменился. Задайте новый код группы." }); }
        }).RequireAuthorization("Teacher").WithSummary("Показать код своей группы");
        routes.MapDelete("/{id:guid}/group", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var owned = await db.Database.SqlQuery<Guid>($"""
                SELECT id AS "Value" FROM study_groups WHERE id={id} FOR UPDATE
                """).ToListAsync(ct);
            if (owned.Count == 0) return Results.NotFound();
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"Users\" SET \"StudyGroupId\"=NULL WHERE \"StudyGroupId\"={id}", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM study_groups WHERE id={id}", ct);
            await transaction.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization("Teacher").WithSummary("Удалить группу, сохранив аккаунты и результаты студентов");
        routes.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (!(await AccessHierarchy.Groups(db, user, ct)).Contains(id)) return Results.NotFound();
            var teacher = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var count = await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE study_groups SET digest=NULL, protected_code=NULL WHERE id={id}", ct);
            return count == 0 ? Results.NotFound() : Results.NoContent();
        }).RequireAuthorization("Teacher").WithSummary("Отключить регистрацию по коду группы");
    }
}
