using System.Globalization;

namespace AVisionPro.Scripting;

public sealed class FlowScriptRuntimeContext : IFlowScriptContext
{
    private readonly IReadOnlyDictionary<string, string> _inputs;
    private readonly Dictionary<string, string> _outputs;

    public FlowScriptRuntimeContext(
        IReadOnlyDictionary<string, string> inputs,
        Dictionary<string, string>? outputs = null)
    {
        _inputs = inputs;
        _outputs = outputs ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public IReadOnlyDictionary<string, string> Outputs => _outputs;

    public bool TryGetInput(string key, out string? value)
    {
        if (_inputs.TryGetValue(key, out var found))
        {
            value = found;
            return true;
        }

        value = null;
        return false;
    }

    public string GetInputString(string key) =>
        TryGetInput(key, out var value) ? value ?? string.Empty : string.Empty;

    public int GetInputInt(string key) =>
        int.TryParse(GetInputString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public float GetInputFloat(string key) =>
        float.TryParse(GetInputString(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0f;

    public bool GetInputBool(string key)
    {
        var text = GetInputString(key).Trim().ToLowerInvariant();
        return text is "1" or "true" or "yes" or "on";
    }

    public T GetInput<T>(string key)
    {
        var text = GetInputString(key);
        var type = typeof(T);

        if (type == typeof(string))
            return (T)(object)text;
        if (type == typeof(bool))
            return (T)(object)GetInputBool(key);
        if (type == typeof(char))
            return (T)(object)(text.Length > 0 ? text[0] : '\0');
        if (type == typeof(byte))
            return (T)(object)(byte.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : (byte)0);
        if (type == typeof(sbyte))
            return (T)(object)(sbyte.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sb) ? sb : (sbyte)0);
        if (type == typeof(short))
            return (T)(object)(short.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : (short)0);
        if (type == typeof(ushort))
            return (T)(object)(ushort.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var us) ? us : (ushort)0);
        if (type == typeof(int))
            return (T)(object)GetInputInt(key);
        if (type == typeof(uint))
            return (T)(object)(uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ui) ? ui : 0u);
        if (type == typeof(long))
            return (T)(object)(long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : 0L);
        if (type == typeof(ulong))
            return (T)(object)(ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ul) ? ul : 0UL);
        if (type == typeof(float))
            return (T)(object)GetInputFloat(key);
        if (type == typeof(double))
            return (T)(object)(double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0d);
        if (type == typeof(decimal))
            return (T)(object)(decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m : 0m);

        throw new NotSupportedException($"脚本输入类型 {type.Name} 不支持");
    }

    public void SetOutput(string sourceKey, object? value)
    {
        _outputs[sourceKey] = value?.ToString() ?? string.Empty;
    }
}
