using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace StudentTests.Api.Data;

public sealed class ApiContractFilter : IOperationFilter
{
    private const string Attempt = """
        {"id":42,"topicId":"civil","totalQuestions":6,"correctAnswers":5,"feedbackMode":"end","completedAt":"2026-12-18T10:15:00Z","memoryFacesCorrect":4,"memoryPlatesCorrect":3,"clientAttemptId":"e2dfa681-4a56-420c-9464-2328619b6121","attemptType":"topic"}
        """;

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var path = context.ApiDescription.RelativePath;
        if (path is "api/admin/memory/faces" or "api/admin/question-images" or "api/admin/import" or "api/admin/import-memory")
        {
            var binary = new OpenApiSchema { Type = "string", Format = "binary" };
            var body = new OpenApiRequestBody { Required = true };
            if (path is "api/admin/memory/faces" or "api/admin/question-images")
            {
                var form = new OpenApiSchema { Type = "object" };
                form.Properties["image"] = binary;
                form.Required.Add("image");
                body.Content["multipart/form-data"] = new OpenApiMediaType { Schema = form };
            }
            else
            {
                body.Content["application/zip"] = new OpenApiMediaType { Schema = binary };
                if (path == "api/admin/import")
                    body.Content["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = new OpenApiMediaType { Schema = binary };
            }
            operation.RequestBody = body;
        }
        if (path == "api/attempts")
        {
            if (context.ApiDescription.HttpMethod == "POST")
            {
                operation.Description = "Сохраните UUID clientAttemptId и запрос на устройстве до отправки. Повтор с тем же телом возвращает 200 и исходный id, новое сохранение — 201. Иное тело с тем же UUID — 409 attempt_conflict. Без UUID каждая отправка создаёт запись. Для topic обязателен topicId. Для короткого теста memory_faces передайте число показанных лиц в totalQuestions, число узнанных в correctAnswers и memoryFacesCorrect, опустите topicId и memoryPlatesCorrect. feedbackMode: each или end.";
                foreach (var media in operation.RequestBody.Content.Values)
                {
                    media.Examples["faces"] = new OpenApiExample { Value = OpenApiAnyFactory.CreateFromJson("""
                        {"attemptType":"memory_faces","clientAttemptId":"667b8434-ca97-4091-a4ec-db34375f622a","totalQuestions":5,"correctAnswers":4,"memoryFacesCorrect":4,"feedbackMode":"end"}
                        """) };
                    media.Examples["topic"] = new OpenApiExample { Value = OpenApiAnyFactory.CreateFromJson("""
                        {"topicId":"civil","totalQuestions":6,"correctAnswers":5,"feedbackMode":"end","memoryFacesCorrect":4,"memoryPlatesCorrect":3,"clientAttemptId":"e2dfa681-4a56-420c-9464-2328619b6121"}
                        """) };
                }
            }
            foreach (var response in operation.Responses.Where(x => x.Key is "200" or "201"))
                foreach (var media in response.Value.Content.Values)
                    media.Example = OpenApiAnyFactory.CreateFromJson(context.ApiDescription.HttpMethod == "GET" ? "[" + Attempt + "]" : Attempt);
        }
        if (path == "api/topics/{topicId}/questions")
            operation.Description = "single, image и boolean — один индекс с нуля; multi — несколько индексов; text — текст; number — число с погрешностью; gaps — ответы по порядку пропусков; matching — пары; order — последовательность; essay — ответ для преподавателя. each показывает оценку после каждого вопроса, end — в конце.";
    }
}
