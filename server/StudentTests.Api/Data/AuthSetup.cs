using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public static class AuthSetup
{
    public static async Task InitializeAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "Users" (
                "Id" uuid PRIMARY KEY,
                "Login" varchar(80) NOT NULL,
                "Email" varchar(320) NOT NULL,
                "DisplayName" varchar(120) NOT NULL,
                "PasswordHash" text NOT NULL,
                "Role" varchar(20) NOT NULL,
                "CreatedAt" timestamptz NOT NULL
            );
            """);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Users\" ADD COLUMN IF NOT EXISTS \"Login\" varchar(80)");
        await db.Database.ExecuteSqlRawAsync("UPDATE \"Users\" SET \"Login\" = \"Email\" WHERE \"Login\" IS NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Users\" ALTER COLUMN \"Login\" SET NOT NULL");
        await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Users_Email\" ON \"Users\" (\"Email\")");
        await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Users_Login\" ON \"Users\" (\"Login\")");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "MobileSessions" (
                "Id" uuid PRIMARY KEY,
                "UserId" uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
                "AccessHash" text NOT NULL,
                "RefreshHash" text NOT NULL,
                "AccessExpiresAt" timestamptz NOT NULL,
                "RefreshExpiresAt" timestamptz NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_MobileSessions_AccessHash" ON "MobileSessions" ("AccessHash");
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_MobileSessions_RefreshHash" ON "MobileSessions" ("RefreshHash");
            """);
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Attempts" ALTER COLUMN "TopicId" DROP NOT NULL;
            ALTER TABLE "Attempts" ADD COLUMN IF NOT EXISTS "ClientAttemptId" uuid;
            ALTER TABLE "Attempts" ADD COLUMN IF NOT EXISTS "PayloadHash" text;
            """);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Attempts\" ADD COLUMN IF NOT EXISTS \"StudentId\" uuid NULL");
        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Attempts_StudentId_ClientAttemptId"
            ON "Attempts" ("StudentId", "ClientAttemptId");
            """);
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE "Attempts" ADD COLUMN IF NOT EXISTS "AttemptType" text NULL;
            ALTER TABLE "Attempts" ADD COLUMN IF NOT EXISTS "IncludesMemory" boolean NULL;
            ALTER TABLE "Attempts" ADD COLUMN IF NOT EXISTS "StartedAt" timestamptz NULL;
            """);
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Attempts\" ADD COLUMN IF NOT EXISTS \"MemoryFacesCorrect\" integer NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Attempts\" ADD COLUMN IF NOT EXISTS \"MemoryPlatesCorrect\" integer NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Attempts\" ADD COLUMN IF NOT EXISTS \"AnswerDetails\" jsonb NOT NULL DEFAULT '[]'::jsonb");
        await db.Database.ExecuteSqlRawAsync("""
            DO $$ BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'FK_Attempts_Users_StudentId') THEN
                    ALTER TABLE "Attempts" ADD CONSTRAINT "FK_Attempts_Users_StudentId"
                        FOREIGN KEY ("StudentId") REFERENCES "Users"("Id") ON DELETE SET NULL;
                END IF;
            END $$;
            """);

        await Invitations.Initialize(db);
        var configuredLogin = app.Configuration["Teacher:Login"];
        if (string.IsNullOrWhiteSpace(configuredLogin)) configuredLogin = app.Configuration["Teacher:Email"];
        var login = configuredLogin?.Trim().ToLowerInvariant();
        var developerLogin = app.Configuration["Developer:Login"]?.Trim().ToLowerInvariant();
        var developerPassword = app.Configuration["Developer:Password"];
        if (!string.IsNullOrWhiteSpace(developerLogin) || !string.IsNullOrWhiteSpace(developerPassword))
        {
            if (string.IsNullOrWhiteSpace(developerLogin) || string.IsNullOrWhiteSpace(developerPassword) || developerLogin == login)
                throw new InvalidOperationException("Configure a separate developer login and password.");
            var developer = await db.Users.SingleOrDefaultAsync(x => x.Login == developerLogin);
            if (developer == null)
            {
                developer = new AppUser { Id = Guid.NewGuid(), Login = developerLogin, Email = developerLogin,
                    Role = "developer", DisplayName = "Разработчик", CreatedAt = DateTimeOffset.UtcNow };
                db.Users.Add(developer);
            }
            if (developer.Role != "developer") throw new InvalidOperationException("Developer login is already in use.");
            var hasher = new PasswordHasher<AppUser>();
            if (string.IsNullOrEmpty(developer.PasswordHash) ||
                hasher.VerifyHashedPassword(developer, developer.PasswordHash, developerPassword) != PasswordVerificationResult.Success)
                developer.PasswordHash = hasher.HashPassword(developer, developerPassword);
            await db.SaveChangesAsync();
        }
        var password = app.Configuration["Teacher:Password"];
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password)) return;
        if (password.Length < 4) throw new InvalidOperationException("Teacher:Password must contain at least 4 characters.");
        var teacher = await db.Users.SingleOrDefaultAsync(x => x.Login == login);
        if (teacher is not null && teacher.Role != "teacher")
            throw new InvalidOperationException("Teacher login is already in use.");
        if (teacher is null)
        {
            var existingTeachers = await db.Users.Where(x => x.Role == "teacher").ToListAsync();
            if (existingTeachers.Count > 1)
                throw new InvalidOperationException("Multiple teacher accounts exist. Select an existing teacher login before changing it.");
            teacher = existingTeachers.SingleOrDefault();
        }
        if (teacher is null)
        {
            teacher = new AppUser { Id = Guid.NewGuid(), Login = login, Email = login, Role = "teacher", CreatedAt = DateTimeOffset.UtcNow };
            db.Users.Add(teacher);
        }
        teacher.Login = login;
        teacher.Email = login;
        teacher.Role = "teacher";
        teacher.DisplayName = app.Configuration["Teacher:Name"]?.Trim() is { Length: > 0 } name ? name : "Ректор";
        teacher.PasswordHash = new PasswordHasher<AppUser>().HashPassword(teacher, password);
        await db.SaveChangesAsync();
    }
}
