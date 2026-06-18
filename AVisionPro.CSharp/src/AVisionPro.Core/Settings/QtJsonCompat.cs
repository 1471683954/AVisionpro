using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AVisionPro.Core.Settings;

/// <summary>
/// Qt JSON uses non-standard escapes: BMP chars as \xHHHH (four hex digits) and
/// sometimes ASCII bytes as \xHH (two hex digits). Neither is valid RFC 8259 JSON.
/// </summary>
public static class QtJsonCompat
{
    private static readonly Regex QtUnicodeEscape4 = new(@"\\x([0-9a-fA-F]{4})", RegexOptions.Compiled);
    private static readonly Regex QtByteEscape2 = new(@"\\x([0-9a-fA-F]{2})", RegexOptions.Compiled);

    public static string Normalize(string json)
    {
        if (string.IsNullOrEmpty(json))
            return json;

        json = json.Trim();
        // 四位：\x6d41 -> \u6d41（流）
        json = QtUnicodeEscape4.Replace(json, @"\u$1");
        // 两位：\x31 -> 1（Qt 对 ASCII 的写法）
        json = QtByteEscape2.Replace(json, match =>
        {
            var value = Convert.ToByte(match.Groups[1].Value, 16);
            return ((char)value).ToString();
        });
        return json;
    }

    /// <summary>先按标准 JSON 解析；失败时再尝试 Qt 非标准 \x 转义（避免破坏 data 内合法反斜杠）。</summary>
    public static T? Deserialize<T>(string json, JsonSerializerOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            return default;

        var trimmed = json.Trim();
        try
        {
            return JsonSerializer.Deserialize<T>(trimmed, options);
        }
        catch (JsonException)
        {
            return JsonSerializer.Deserialize<T>(Normalize(trimmed), options);
        }
    }
}
