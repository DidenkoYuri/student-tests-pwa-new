using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public static class SeedData
{
    private static readonly Question[] CriminalQuestions =
    [
        new() { SortOrder = 1, Type = "single", Text = "Как УК РФ определяет преступление?", Options = ["Виновно совершённое общественно опасное деяние, запрещённое Кодексом под угрозой наказания", "Любое нарушение правил организации", "Только действие, причинившее материальный ущерб"], CorrectAnswers = [0], Explanation = "Преступлением признаётся виновно совершённое общественно опасное деяние, запрещённое УК РФ под угрозой наказания." },
        new() { SortOrder = 2, Type = "single", Text = "С какого возраста по общему правилу наступает уголовная ответственность?", Options = ["С 16 лет", "С 14 лет за любое преступление", "С 18 лет"], CorrectAnswers = [0], Explanation = "Общее правило — уголовной ответственности подлежит лицо, достигшее 16 лет. Для отдельных составов закон устанавливает ответственность с 14 лет." },
        new() { SortOrder = 3, Type = "multi", Text = "Какие формы вины предусматривает УК РФ?", Hint = "Выберите все верные варианты", Options = ["Умысел", "Неосторожность", "Незнание закона"], CorrectAnswers = [0, 1], Explanation = "УК РФ предусматривает две формы вины: умысел и неосторожность." },
        new() { SortOrder = 4, Type = "single", Text = "С какого возраста ответственность наступает за отдельные прямо перечисленные в УК РФ преступления?", Options = ["С 14 лет", "С 12 лет", "Всегда с 16 лет"], CorrectAnswers = [0], Explanation = "За преступления, перечисленные в части 2 статьи 20 УК РФ, ответственность наступает с 14 лет." },
        new() { SortOrder = 5, Type = "text", Text = "Как называется форма вины, при которой лицо осознаёт общественную опасность действий и желает их совершить?", AcceptedTextAnswers = ["умысел", "умышленная форма вины"], Explanation = "УК РФ различает прямой и косвенный умысел; в обоих случаях лицо осознаёт общественную опасность деяния." },
        new() { SortOrder = 6, Type = "multi", Text = "Что относится к обстоятельствам, исключающим преступность деяния?", Hint = "Выберите верные варианты", Options = ["Необходимая оборона", "Крайняя необходимость", "Обычная ссора"], CorrectAnswers = [0, 1], Explanation = "Необходимая оборона и крайняя необходимость предусмотрены УК РФ как обстоятельства, исключающие преступность деяния." }
    ];

    public static async Task InitializeAsync(WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Topics\" ADD COLUMN IF NOT EXISTS \"IsActive\" boolean NOT NULL DEFAULT TRUE");

        var migratedLaborTopic = await db.Topics.AnyAsync(x => x.Id == "labor");
        if (migratedLaborTopic)
        {
            if (!await db.Topics.AnyAsync(x => x.Id == "criminal"))
            {
                db.Topics.Add(new Topic { Id = "criminal", Title = "Уголовный кодекс", Description = "Преступление, вина и уголовная ответственность", SortOrder = 1 });
                await db.SaveChangesAsync();
            }
            await db.Database.ExecuteSqlRawAsync("UPDATE \"Questions\" SET \"TopicId\" = 'criminal' WHERE \"TopicId\" = 'labor'");
            await db.Database.ExecuteSqlRawAsync("UPDATE \"Attempts\" SET \"TopicId\" = 'criminal' WHERE \"TopicId\" = 'labor'");
            var oldTopic = await db.Topics.SingleAsync(x => x.Id == "labor");
            db.Topics.Remove(oldTopic);
            await db.SaveChangesAsync();
        }

        var topicList = await db.Topics.ToListAsync();
        var criminalTopic = topicList.SingleOrDefault(x => x.Id == "criminal");
        if (criminalTopic is null)
        {
            criminalTopic = new Topic { Id = "criminal", SortOrder = 1 };
            db.Topics.Add(criminalTopic);
        }
        criminalTopic.Title = "Уголовный кодекс";
        criminalTopic.Description = "Преступление, вина и уголовная ответственность";
        criminalTopic.SortOrder = 1;

        EnsureTopic(topicList, db, "civil", "Гражданское право", "Сделки, обязательства и собственность", 2);
        EnsureTopic(topicList, db, "admin", "Административное право", "Правонарушения и ответственность", 3);
        await db.SaveChangesAsync();

        var currentCriminalQuestions = await db.Questions.Where(x => x.TopicId == "criminal").OrderBy(x => x.SortOrder).ToListAsync();
        if (migratedLaborTopic)
        {
            db.Questions.RemoveRange(currentCriminalQuestions);
            currentCriminalQuestions.Clear();
        }
        for (var index = 0; index < CriminalQuestions.Length; index++)
        {
            var source = CriminalQuestions[index];
            if (index < currentCriminalQuestions.Count)
            {
                var existing = currentCriminalQuestions[index];
                existing.SortOrder = source.SortOrder;
                existing.Type = source.Type;
                existing.Text = source.Text;
                existing.Hint = source.Hint;
                existing.Options = source.Options;
                existing.CorrectAnswers = source.CorrectAnswers;
                existing.AcceptedTextAnswers = source.AcceptedTextAnswers;
                existing.Explanation = source.Explanation;
            }
            else
            {
                db.Questions.Add(new Question
                {
                    TopicId = "criminal", SortOrder = source.SortOrder, Type = source.Type,
                    Text = source.Text, Hint = source.Hint, Options = source.Options,
                    CorrectAnswers = source.CorrectAnswers, AcceptedTextAnswers = source.AcceptedTextAnswers,
                    Explanation = source.Explanation
                });
            }
        }
        await db.SaveChangesAsync();
    }

    private static void EnsureTopic(List<Topic> topics, AppDbContext db, string id, string title, string description, int sortOrder)
    {
        var topic = topics.SingleOrDefault(x => x.Id == id);
        if (topic is null)
        {
            db.Topics.Add(new Topic { Id = id, Title = title, Description = description, SortOrder = sortOrder });
            return;
        }
        topic.Title = title;
        topic.Description = description;
        topic.SortOrder = sortOrder;
    }
}
