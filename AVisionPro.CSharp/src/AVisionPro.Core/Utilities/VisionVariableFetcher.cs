namespace AVisionPro.Core.Utilities;

public static class VisionVariableFetcher
{
    public static bool IsMatLikeType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type))
            return false;

        var t = type.Trim().ToLowerInvariant();
        return t is "mat" or "image" or "img" || t.Contains("mat");
    }
}
