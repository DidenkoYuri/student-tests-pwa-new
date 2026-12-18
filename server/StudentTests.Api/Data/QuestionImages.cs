namespace StudentTests.Api.Data;

public static class QuestionImages
{
    public static bool AllowedUrl(string? url) => string.IsNullOrWhiteSpace(url) ||
        (url.StartsWith("/uploads/questions/", StringComparison.Ordinal) && !url.Contains("..") &&
         !url.Contains('\\') && url["/uploads/questions/".Length..].IndexOf('/') < 0);

    public static bool Matches(string extension, byte[] bytes) => bytes.Length >= 12 && (extension switch
    {
        ".jpg" or ".jpeg" => bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff,
        ".png" => bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137,80,78,71,13,10,26,10 }),
        ".webp" => bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
        ".gif" => bytes.AsSpan(0, 6).SequenceEqual("GIF87a"u8) || bytes.AsSpan(0, 6).SequenceEqual("GIF89a"u8),
        _ => false
    });
}
