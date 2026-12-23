using Microsoft.EntityFrameworkCore;

namespace StudentTests.Api.Data;

public sealed record GradeScaleValues(int Grade3, int Grade4, int Grade5);

public static class GradeScale
{
    public static async Task Initialize(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS grade_scale (
                id integer PRIMARY KEY CHECK (id = 1),
                grade3 integer NOT NULL, grade4 integer NOT NULL, grade5 integer NOT NULL,
                CHECK (0 < grade3 AND grade3 < grade4 AND grade4 < grade5 AND grade5 <= 100)
            );
            INSERT INTO grade_scale VALUES (1, 50, 70, 90) ON CONFLICT DO NOTHING;
            """);
    }

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/grade-scale").WithTags("Оценки");
        routes.MapGet("", async (AppDbContext db, CancellationToken ct) =>
            await db.Database.SqlQueryRaw<GradeScaleValues>("SELECT grade3 AS \"Grade3\", grade4 AS \"Grade4\", grade5 AS \"Grade5\" FROM grade_scale WHERE id=1").SingleAsync(ct))
            .RequireAuthorization().WithSummary("Текущая шкала оценок");
        routes.MapPut("", async (GradeScaleValues scale, AppDbContext db, CancellationToken ct) =>
        {
            if (scale.Grade3 <= 0 || scale.Grade3 >= scale.Grade4 || scale.Grade4 >= scale.Grade5 || scale.Grade5 > 100)
                return Results.BadRequest(new { message = "Пороги должны возрастать и находиться в диапазоне 1–100%." });
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE grade_scale SET grade3={scale.Grade3}, grade4={scale.Grade4}, grade5={scale.Grade5} WHERE id=1", ct);
            return Results.Ok(scale);
        }).RequireAuthorization("Teacher").WithSummary("Изменить общую шкалу оценок");
    }
}
