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
                "Email" varchar(320) NOT NULL,
                "DisplayName" varchar(120) NOT NULL,
                "PasswordHash" text NOT NULL,
                "Role" varchar(20) NOT NULL,
                "CreatedAt" timestamptz NOT NULL
            );
            """);
        await db.Database.ExecuteSqlRawAsync("CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Users_Email\" ON \"Users\" (\"Email\")");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Attempts\" ADD COLUMN IF NOT EXISTS \"StudentId\" uuid NULL");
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

        var email = app.Configuration["Teacher:Email"]?.Trim().ToLowerInvariant();
        var password = app.Configuration["Teacher:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;
        if (password.Length < 12) throw new InvalidOperationException("Teacher:Password must contain at least 12 characters.");
        var teacher = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        if (teacher is null)
        {
            teacher = new AppUser { Id = Guid.NewGuid(), Email = email, Role = "teacher", CreatedAt = DateTimeOffset.UtcNow };
            db.Users.Add(teacher);
        }
        teacher.Role = "teacher";
        teacher.DisplayName = app.Configuration["Teacher:Name"]?.Trim() is { Length: > 0 } name ? name : "Преподаватель";
        teacher.PasswordHash = new PasswordHasher<AppUser>().HashPassword(teacher, password);
        await db.SaveChangesAsync();
    }
}
