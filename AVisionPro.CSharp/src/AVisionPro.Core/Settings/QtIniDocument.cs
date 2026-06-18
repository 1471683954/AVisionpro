using System.Text;

namespace AVisionPro.Core.Settings;

/// <summary>Qt QSettings IniFormat 风格的 INI 文档（读写原始字符串，转义由 <see cref="QtIniSettings"/> 处理）。</summary>
internal sealed class QtIniDocument
{
    private readonly Dictionary<string, Dictionary<string, string>> _sections = new(StringComparer.Ordinal);
    private readonly List<string> _sectionOrder = [];

    public bool ContainsSection(string section) => _sections.ContainsKey(section);

    public void AddSection(string section)
    {
        if (_sections.ContainsKey(section))
            return;

        _sections[section] = new Dictionary<string, string>(StringComparer.Ordinal);
        _sectionOrder.Add(section);
    }

    public void RemoveSection(string section)
    {
        if (!_sections.Remove(section))
            return;

        _sectionOrder.Remove(section);
    }

    public string? GetRawValue(string section, string key)
    {
        if (!_sections.TryGetValue(section, out var keys))
            return null;

        return keys.TryGetValue(key, out var value) ? value : null;
    }

    public void SetRawValue(string section, string key, string value)
    {
        AddSection(section);
        _sections[section][key] = value;
    }

    public IReadOnlyList<string> GetKeys(string section)
    {
        if (!_sections.TryGetValue(section, out var keys))
            return [];

        return keys.Keys.ToList();
    }

    public static QtIniDocument Load(string path)
    {
        var document = new QtIniDocument();
        if (!File.Exists(path))
            return document;

        var text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text[1..];

        string? section = null;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0 || line[0] is ';' or '#')
                continue;

            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                document.AddSection(section);
                continue;
            }

            if (section == null)
                continue;

            var separator = line.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = line[..separator].Trim();
            if (key.Length == 0)
                continue;

            var value = line[(separator + 1)..].Trim();
            document.SetRawValue(section, key, value);
        }

        return document;
    }

    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var sb = new StringBuilder();
        foreach (var section in _sectionOrder)
        {
            if (!_sections.TryGetValue(section, out var keys) || keys.Count == 0)
                continue;

            sb.Append('[').Append(section).AppendLine("]");
            foreach (var (key, value) in keys)
                sb.Append(key).Append('=').AppendLine(value);
            sb.AppendLine();
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
