using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public static class SeedData
{
    public static async Task InitializeAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Topics\" ADD COLUMN IF NOT EXISTS \"Instruction\" text NULL");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Topics\" ADD COLUMN IF NOT EXISTS \"BlockScreenCopy\" boolean NOT NULL DEFAULT TRUE");
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Topics\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT TRUE");
        // Seed the example once. Deleting it later must not recreate it on restart.
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS application_migrations (name text PRIMARY KEY);
            """);
        await using var tx = await db.Database.BeginTransactionAsync();
        var inserted = await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO application_migrations(name) VALUES ('example-catalog-v1') ON CONFLICT DO NOTHING
            """);
        if (inserted == 1 && !await db.Topics.AnyAsync(t => t.Id == "example-criminal-law"))
        {
            db.Topics.Add(new Topic
            {
                Id = "example-criminal-law", Title = "Пример · Уголовное право",
                Description = "Пример тематического теста по общим понятиям уголовного права", SortOrder = 1000,
                Questions = [
                    new Question { SortOrder = 1, Type = "single", Text = "Как называется умысел, при котором лицо желает наступления последствий?",
                        Options = ["Прямой", "Косвенный", "Преступная небрежность"], CorrectAnswers = [0], Explanation = "При прямом умысле лицо желает наступления общественно опасных последствий." },
                    new Question { SortOrder = 2, Type = "single", Text = "Как называется совместное умышленное участие двух или более лиц в совершении умышленного преступления?",
                        Options = ["Соучастие", "Неосторожность", "Рецидив"], CorrectAnswers = [0], Explanation = "Это соучастие в преступлении." },
                    new Question { SortOrder = 3, Type = "single", Text = "Какая форма вины включает легкомыслие и небрежность?",
                        Options = ["Умысел", "Неосторожность", "Мотив"], CorrectAnswers = [1], Explanation = "Неосторожность подразделяется на легкомыслие и небрежность." }
                ]
            });
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
    }
}

