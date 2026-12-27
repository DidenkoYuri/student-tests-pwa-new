using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Claims;
using StudentTests.Api.Data;
using StudentTests.Api.Models;
using Microsoft.OpenApi.Models;

internal static class MemoryEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Память");
        routes.MapGet("/api/memory-items", async (IWebHostEnvironment env, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (http.User.IsInRole("student"))
            {
                var student = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
                var assigned = await db.Database.SqlQuery<bool>($"""
                    SELECT EXISTS(SELECT 1 FROM test_assignments a JOIN "Users" u ON u."Id"={student}
                      AND (a.student_id=u."Id" OR a.group_id=u."StudyGroupId")
                      AND (a.include_memory OR a.mode IN ('memory','memory_faces','memory_plates')) AND (a.starts_at IS NULL OR a.starts_at <= now())
                      AND (a.ends_at IS NULL OR a.ends_at > now())) AS "Value"
                    """).SingleAsync(ct);
                if (!assigned) return Results.Forbid();
            }
            var file = Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", "memory-pool.json");
            if (!File.Exists(file)) return Results.Ok(new MemoryPool());
            return Results.Text(await File.ReadAllTextAsync(file, ct), "application/json");
        }).RequireAuthorization().WithSummary("Материалы для запоминания").Produces<MemoryPool>(200).Produces<ApiError>(404).Produces<ApiError>(500);

        routes.MapGet("/api/admin/memory", async (IWebHostEnvironment env, CancellationToken ct) =>
            Results.Ok(await MemoryPoolStore.Read(env, ct))).RequireAuthorization("Teacher").WithSummary("Редактируемый набор памяти").Produces<MemoryPool>(200).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);

        routes.MapPost("/api/admin/memory/plates", async (MemoryPlateRequest request, IWebHostEnvironment env, CancellationToken ct) =>
        {
            var value = request.Value?.Trim().ToUpperInvariant();
            if (!MemoryPoolStore.ValidPlate(value)) return Results.BadRequest(new { code = "invalid_request", message = "Укажите номер в формате А123ВС 77." });
            await MemoryPoolStore.Gate.WaitAsync(ct);
            try
            {
                var pool = await MemoryPoolStore.Read(env, ct);
                if (pool.Plates.Any(p => string.Equals(p.Value, value, StringComparison.OrdinalIgnoreCase)))
                    return Results.Conflict(new { code = "conflict", message = "Такой номер уже добавлен." });
                var plate = new MemoryPlate(Guid.NewGuid().ToString("N"), value!);
                pool.Plates.Add(plate);
                await MemoryPoolStore.Save(env, pool, ct);
                return Results.Ok(plate);
            }
            finally { MemoryPoolStore.Gate.Release(); }
        }).RequireAuthorization("Teacher").WithSummary("Добавление номера").Produces<MemoryPlate>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(409).Produces<ApiError>(500);

        routes.MapPost("/api/admin/memory/faces", async (HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!request.HasFormContentType || request.ContentLength is > 5_100_000)
                return Results.BadRequest(new { code = "invalid_request", message = "Передайте фотографию до 5 МБ." });
            var form = await request.ReadFormAsync(ct);
            var file = form.Files.GetFile("image");
            if (file is null || file.Length is < 1 or > 5_000_000)
                return Results.BadRequest(new { code = "invalid_request", message = "Выберите фотографию до 5 МБ." });
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp" or ".gif"))
                return Results.BadRequest(new { code = "invalid_request", message = "Поддерживаются JPG, PNG, WEBP и GIF." });
            await using var source = file.OpenReadStream();
            var signature = new byte[12];
            var read = await source.ReadAtLeastAsync(signature, 12, throwOnEndOfStream: false, cancellationToken: ct);
            var valid = read >= 12 && (extension switch
            {
                ".jpg" or ".jpeg" => signature[0] == 0xff && signature[1] == 0xd8 && signature[2] == 0xff,
                ".png" => signature.AsSpan(0, 8).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10 }),
                ".webp" => signature.AsSpan(0, 4).SequenceEqual("RIFF"u8) && signature.AsSpan(8, 4).SequenceEqual("WEBP"u8),
                ".gif" => signature.AsSpan(0, 6).SequenceEqual("GIF87a"u8) || signature.AsSpan(0, 6).SequenceEqual("GIF89a"u8),
                _ => false
            });
            if (!valid) return Results.BadRequest(new { code = "invalid_request", message = "Содержимое файла не соответствует формату изображения." });
            await MemoryPoolStore.Gate.WaitAsync(ct);
            try
            {
                var pool = await MemoryPoolStore.Read(env, ct);
                var id = Guid.NewGuid().ToString("N");
                var name = id + extension;
                var dir = Path.Combine(MemoryPoolStore.Root(env), "memory");
                Directory.CreateDirectory(dir);
                await using (var target = File.Create(Path.Combine(dir, name)))
                {
                    await target.WriteAsync(signature.AsMemory(0, read), ct);
                    await source.CopyToAsync(target, ct);
                }
                var face = new MemoryFace(id, "/uploads/memory/" + name);
                pool.Faces.Add(face);
                await MemoryPoolStore.Save(env, pool, ct);
                return Results.Ok(face);
            }
            finally { MemoryPoolStore.Gate.Release(); }
        }).RequireAuthorization("Teacher").WithSummary("Добавление лица").Produces<MemoryFace>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(413).Produces<ApiError>(500);

        routes.MapDelete("/api/admin/memory/{kind}/{id}", async (string kind, string id, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (kind is not ("faces" or "plates")) return Results.BadRequest();
            await MemoryPoolStore.Gate.WaitAsync(ct);
            try
            {
                var pool = await MemoryPoolStore.Read(env, ct);
                var face = kind == "faces" ? pool.Faces.FirstOrDefault(x => x.Id == id) : null;
                var removed = kind == "faces" ? pool.Faces.RemoveAll(x => x.Id == id) : pool.Plates.RemoveAll(x => x.Id == id);
                if (removed == 0) return Results.NotFound(new { code = "not_found", message = "Элемент не найден." });
                await MemoryPoolStore.Save(env, pool, ct);
                if (face is not null && face.ImageUrl.StartsWith("/uploads/memory/", StringComparison.Ordinal) &&
                    !pool.Faces.Any(x => x.ImageUrl == face.ImageUrl))
                {
                    var name = face.ImageUrl["/uploads/memory/".Length..];
                    if (name == Path.GetFileName(name) && !name.Contains('\\') && name != "..")
                    {
                        var path = Path.Combine(MemoryPoolStore.Root(env), "memory", name);
                        if (File.Exists(path)) File.Delete(path);
                    }
                }
                return Results.NoContent();
            }
            finally { MemoryPoolStore.Gate.Release(); }
        }).RequireAuthorization("Teacher").WithSummary("Удаление элемента памяти").Produces(204).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(404).Produces<ApiError>(500);
    }
}
