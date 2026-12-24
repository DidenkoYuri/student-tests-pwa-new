using Microsoft.EntityFrameworkCore;

namespace StudentTests.Api.Data;

public sealed record MemorySettingRequest(bool Enabled);
public static class MemorySettings
{
    public static Task Initialize(AppDbContext db) => db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS memory_settings (
          id integer PRIMARY KEY CHECK (id=1), enabled boolean NOT NULL
        );
        INSERT INTO memory_settings(id,enabled) VALUES (1,true) ON CONFLICT DO NOTHING;
        """);
    public static async Task<bool> Enabled(AppDbContext db, CancellationToken ct) =>
        await db.Database.SqlQuery<bool>($"""SELECT enabled AS "Value" FROM memory_settings WHERE id=1""").SingleAsync(ct);
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/memory-settings", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(new { enabled = await Enabled(db, ct) })).RequireAuthorization().WithTags("Память");
        app.MapPut("/api/admin/memory/settings", async (MemorySettingRequest request, AppDbContext db, CancellationToken ct) =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE memory_settings SET enabled={request.Enabled} WHERE id=1", ct);
            return Results.Ok(new { enabled = request.Enabled });
        }).RequireAuthorization("Teacher").WithTags("Память");
    }
}
