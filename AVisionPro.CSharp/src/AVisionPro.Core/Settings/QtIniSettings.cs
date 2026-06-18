using System.Text;

namespace AVisionPro.Core.Settings;

public sealed class QtIniSettings
{
    private QtIniDocument? _data;
    private string? _path;

    public string ConfigPath => _path ?? QtSettingsPaths.ConfigFilePath();

    public bool Exists => File.Exists(ConfigPath);

    public void Reload()
    {
        _path = QtSettingsPaths.ConfigFilePath();
        _data = File.Exists(_path) ? QtIniDocument.Load(_path) : new QtIniDocument();
    }

    public string? GetValue(string section, string key)
    {
        _data ??= LoadOrEmpty();
        var raw = _data.GetRawValue(section, key);
        return raw == null ? null : UnescapeQtIniValue(raw);
    }

    public IReadOnlyList<string> GetKeys(string section)
    {
        _data ??= LoadOrEmpty();
        return _data.GetKeys(section);
    }

    public void SetValue(string section, string key, string value)
    {
        _data ??= LoadOrEmpty();
        if (!_data.ContainsSection(section))
            _data.AddSection(section);

        _data.SetRawValue(section, key, EscapeQtIniValue(value));
    }

    public void RemoveSection(string section)
    {
        _data ??= LoadOrEmpty();
        _data.RemoveSection(section);
    }

    public void Save()
    {
        _data ??= new QtIniDocument();
        _path ??= QtSettingsPaths.ConfigFilePath();
        _data.Save(_path);
    }

    internal static string EscapeQtIniValue(string value)
    {
        if (value.Any(c => c is '\n' or '\r' or '\t' or '"' or '\\'))
        {
            var escaped = value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\t", "\\t");
            return $"\"{escaped}\"";
        }

        return value;
    }

    /// <summary>
    /// QSettings INI: quoted values use backslash escapes (\" \\ \n \t \r).
    /// </summary>
    internal static string UnescapeQtIniValue(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
            value = value[1..^1];

        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i + 1 >= value.Length)
            {
                sb.Append(value[i]);
                continue;
            }

            switch (value[i + 1])
            {
                case '\\':
                    sb.Append('\\');
                    i++;
                    break;
                case '"':
                    sb.Append('"');
                    i++;
                    break;
                case 'n':
                    sb.Append('\n');
                    i++;
                    break;
                case 't':
                    sb.Append('\t');
                    i++;
                    break;
                case 'r':
                    sb.Append('\r');
                    i++;
                    break;
                case 'x' when i + 3 < value.Length
                    && IsHex(value[i + 2]) && IsHex(value[i + 3]):
                {
                    var run = new List<byte>();
                    while (i + 3 < value.Length
                           && value[i] == '\\' && value[i + 1] == 'x'
                           && IsHex(value[i + 2]) && IsHex(value[i + 3]))
                    {
                        run.Add(Convert.ToByte(value.Substring(i + 2, 2), 16));
                        i += 4;
                    }

                    sb.Append(Encoding.UTF8.GetString(run.ToArray()));
                    break;
                }
                default:
                    sb.Append('\\');
                    break;
            }
        }

        return sb.ToString();
    }

    private static bool IsHex(char c) =>
        c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    private QtIniDocument LoadOrEmpty()
    {
        Reload();
        return _data ?? new QtIniDocument();
    }
}
