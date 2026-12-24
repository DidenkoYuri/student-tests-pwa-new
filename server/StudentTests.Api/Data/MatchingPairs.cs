namespace StudentTests.Api.Data;

internal static class MatchingPairs
{
    public static bool TryNormalize(string value, out string normalized)
    {
        var parts = value.Split(['|', '/', '\\'], StringSplitOptions.TrimEntries);
        normalized = parts.Length == 2 && parts.All(part => !string.IsNullOrWhiteSpace(part))
            ? $"{parts[0]} | {parts[1]}" : "";
        return normalized.Length > 0;
    }

    public static string Normalize(string value) =>
        TryNormalize(value, out var normalized) ? normalized : value.Trim();
}
