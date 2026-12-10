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
        if (await db.Topics.AnyAsync()) return;

        var topics = new[]
        {
            new Topic { Id = "labor", Title = "Трудовое право", Description = "Права работников и работодателей", SortOrder = 1 },
            new Topic { Id = "civil", Title = "Гражданское право", Description = "Сделки, обязательства и собственность", SortOrder = 2 },
            new Topic { Id = "admin", Title = "Административное право", Description = "Правонарушения и ответственность", SortOrder = 3 }
        };
        db.Topics.AddRange(topics);
        db.Questions.AddRange(
            new Question { TopicId = "labor", SortOrder = 1, Type = "single", Text = "Какова нормальная продолжительность рабочей недели?", Options = ["Не более 40 часов", "Не более 36 часов", "Не более 48 часов"], CorrectAnswers = [0], Explanation = "Нормальная продолжительность рабочего времени не может превышать 40 часов в неделю." },
            new Question { TopicId = "labor", SortOrder = 2, Type = "multi", Text = "Что работодатель обязан обеспечить сотруднику?", Hint = "Выберите все верные варианты", Options = ["Безопасные условия труда", "Своевременную выплату зарплаты", "Оплату личного транспорта во всех случаях"], CorrectAnswers = [0, 1], Explanation = "Работодатель обязан обеспечить безопасность труда и выплачивать зарплату в установленные сроки." },
            new Question { TopicId = "labor", SortOrder = 3, Type = "text", Text = "Как называется раздел с прошлыми результатами?", AcceptedTextAnswers = ["история", "результаты"], Explanation = "В разделе «История» хранятся завершённые попытки и их результаты." },
            new Question { TopicId = "civil", SortOrder = 1, Type = "single", Text = "Что является сделкой?", Options = ["Действие, направленное на установление, изменение или прекращение гражданских прав", "Любое устное обещание", "Только договор купли-продажи"], CorrectAnswers = [0], Explanation = "Сделка направлена на установление, изменение или прекращение гражданских прав и обязанностей." },
            new Question { TopicId = "admin", SortOrder = 1, Type = "single", Text = "Какой акт устанавливает общие положения об административных правонарушениях в России?", Options = ["КоАП РФ", "Трудовой кодекс РФ", "Гражданский кодекс РФ"], CorrectAnswers = [0], Explanation = "Общие положения об административных правонарушениях установлены КоАП РФ." }
        );
        await db.SaveChangesAsync();
    }
}
