using System.IO.Compression;

namespace StudentTests.Api.Data;

public static class AndroidRelease
{
    const long Limit = 24 * 1024 * 1024;
    static string DirectoryPath(IWebHostEnvironment env) =>
        Path.Combine(env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot"), "uploads", "android");
    static string Published(IWebHostEnvironment env) => Path.Combine(DirectoryPath(env), "ProfPractica.apk");

    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Мобильное приложение");
        routes.MapGet("/api/mobile/android/status", (IWebHostEnvironment env, HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-store";
            return Results.Ok(new { published = File.Exists(Published(env)) });
        }).WithSummary("Наличие опубликованного APK");

        routes.MapGet("/api/mobile/android/download", (IWebHostEnvironment env, HttpResponse response) =>
        {
            response.Headers.CacheControl = "no-store";
            try
            {
                var file = new FileStream(Published(env), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                return Results.File(file, "application/vnd.android.package-archive", "ProfPractica.apk");
            }
            catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return Results.NotFound();
            }
        }).WithSummary("Скачать актуальный APK");

        routes.MapPost("/api/admin/android-release", Upload).RequireAuthorization("Developer")
            .Accepts<Stream>("application/vnd.android.package-archive")
            .WithSummary("Опубликовать APK для Android");
    }

    static async Task<IResult> Upload(HttpRequest request, IWebHostEnvironment env, CancellationToken ct)
    {
        if (request.ContentType != "application/vnd.android.package-archive")
            return Results.StatusCode(415);
        if (request.ContentLength > Limit) return Results.StatusCode(413);
        var directory = Directory.CreateDirectory(DirectoryPath(env));
        var temp = Path.Combine(directory.FullName, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int n;
                while ((n = await request.Body.ReadAsync(buffer, ct)) > 0)
                {
                    if (output.Length + n > Limit) return Results.StatusCode(413);
                    await output.WriteAsync(buffer.AsMemory(0, n), ct);
                }
            }
            using (var archive = ZipFile.OpenRead(temp))
                if (archive.GetEntry("AndroidManifest.xml") is not { Length: > 0 })
                    return Results.BadRequest(new { message = "В APK отсутствует AndroidManifest.xml." });
            File.Move(temp, Published(env), overwrite: true);
            return Results.NoContent();
        }
        catch (InvalidDataException)
        {
            return Results.BadRequest(new { message = "Не удалось прочитать APK." });
        }
        finally { File.Delete(temp); }
    }
}
