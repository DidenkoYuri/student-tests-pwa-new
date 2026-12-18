using System.Text.Json;
using System.Text.RegularExpressions;

namespace StudentTests.Api.Data;

public sealed record MemoryFace(string Id, string ImageUrl);
public sealed record MemoryPlate(string Id, string Value);
public sealed class MemoryPool
{
    public List<MemoryFace> Faces { get; set; } = [];
    public List<MemoryPlate> Plates { get; set; } = [];
}

public static class MemoryPoolStore
{
    public static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public static string Root(IWebHostEnvironment env) => Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads");
    public static async Task<MemoryPool> Read(IWebHostEnvironment env, CancellationToken ct)
    {
        var path = Path.Combine(Root(env), "memory-pool.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<MemoryPool>(await File.ReadAllTextAsync(path, ct), Json) ?? new() : new();
    }
    public static async Task Save(IWebHostEnvironment env, MemoryPool pool, CancellationToken ct)
    {
        Directory.CreateDirectory(Root(env));
        var path = Path.Combine(Root(env), "memory-pool.json");
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(pool, Json), ct);
        File.Move(temp, path, true);
    }
    public static bool ValidPlate(string? value) => value is not null && Regex.IsMatch(value, @"^[АВЕКМНОРСТУХABEKMHOPCTYX]\d{3}[АВЕКМНОРСТУХABEKMHOPCTYX]{2} \d{2,3}$", RegexOptions.IgnoreCase);
}
