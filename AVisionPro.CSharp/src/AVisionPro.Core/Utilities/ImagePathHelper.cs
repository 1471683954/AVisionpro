using System.Text.Json;
using System.Text.RegularExpressions;

namespace AVisionPro.Core.Utilities;

public static class ImagePathHelper
{
    public static string SanitizePathPart(string text)
    {
        var cleaned = text.Trim();
        return Regex.Replace(cleaned, @"[\\/:*?""<>|]", "_");
    }

    public static string ResolvePathSegments(
        JsonElement segments,
        Func<string, string> resolveSource,
        Func<string, string>? resolvePlc = null)
    {
        if (segments.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var path = string.Empty;
        foreach (var value in segments.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Object)
                continue;

            var segment = value;
            var type = segment.TryGetProperty("type", out var typeEl)
                ? typeEl.GetString() ?? "fixed"
                : "fixed";

            switch (type)
            {
                case "fixed":
                    if (segment.TryGetProperty("value", out var fixedVal))
                        path += fixedVal.GetString() ?? string.Empty;
                    break;
                case "source":
                    if (segment.TryGetProperty("sourceNodeId", out var sourceId))
                        path += SanitizePathPart(resolveSource(sourceId.GetString() ?? string.Empty));
                    break;
                case "plc":
                    if (resolvePlc != null && segment.TryGetProperty("variableId", out var varId))
                        path += SanitizePathPart(resolvePlc(varId.GetString() ?? string.Empty));
                    break;
                case "time":
                    var format = segment.TryGetProperty("format", out var fmtEl)
                        ? fmtEl.GetString() ?? "yyyyMMdd_HHmmss"
                        : "yyyyMMdd_HHmmss";
                    path += DateTime.Now.ToString(format);
                    break;
            }
        }

        return path;
    }

    public static bool SaveImageData(byte[] imageData, string filePath, out string? errorMessage)
    {
        if (imageData.Length == 0)
        {
            errorMessage = "图像数据为空";
            return false;
        }

        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllBytes(filePath, imageData);
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = $"保存图像失败: {ex.Message}";
            return false;
        }
    }
}
