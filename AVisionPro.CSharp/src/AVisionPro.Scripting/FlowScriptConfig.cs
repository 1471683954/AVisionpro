using System.Text.Json.Nodes;

namespace AVisionPro.Scripting;

public sealed class FlowScriptVariableItem
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public ScriptPortValueType ValueType { get; init; } = ScriptPortValueType.String;
    public string SourceKey { get; init; } = string.Empty;
}

public sealed class FlowScriptReferenceItem
{
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
}

public static class FlowScriptConfig
{
    public const string ScriptSourceKey = "scriptSource";
    public const string ScriptClassNameKey = "scriptClassName";
    public const string ScriptInputsKey = "scriptInputs";
    public const string ScriptOutputsKey = "scriptOutputs";
    public const string ReferencesKey = "references";
    public const string DllVersionKey = "dllVersion";
    public const string DllRelativePathKey = "dllRelativePath";
    public const string DefaultClassName = "ScriptModule";

    public const string DefaultScriptSource =
        """
        using AVisionPro.Scripting;

        public sealed class ScriptModule : IFlowScript
        {
            public void Run(IFlowScriptContext ctx)
            {
                var value = ctx.GetInputString("input1");
                ctx.SetOutput("out_1", value);
            }
        }
        """;

    public static void EnsureDefaults(JsonObject config)
    {
        if (IsScriptSourceEmpty(config))
            config[ScriptSourceKey] = DefaultScriptSource;
        if (string.IsNullOrWhiteSpace(config[ScriptClassNameKey]?.ToString()))
            config[ScriptClassNameKey] = DefaultClassName;
        config[ScriptInputsKey] ??= new JsonArray();
        config[ScriptOutputsKey] ??= new JsonArray();
        config[ReferencesKey] ??= new JsonArray();
        if (config[DllVersionKey] == null)
            config[DllVersionKey] = 0;
    }

    public static void ApplyNewNodeDefaults(JsonObject config)
    {
        EnsureDefaults(config);
        if (GetInputs(config).Count == 0)
            SetInputs(config, [CreateDefaultInput(1)]);
        if (GetOutputs(config).Count == 0)
            SetOutputs(config, [CreateDefaultOutput(1)]);
    }

    public static bool IsScriptSourceEmpty(JsonObject config) =>
        config[ScriptSourceKey] == null
        || string.IsNullOrWhiteSpace(config[ScriptSourceKey]?.ToString());

    public static string GetScriptSource(JsonObject config)
    {
        EnsureDefaults(config);
        return config[ScriptSourceKey]?.ToString() ?? DefaultScriptSource;
    }

    public static string GetScriptClassName(JsonObject config)
    {
        EnsureDefaults(config);
        return config[ScriptClassNameKey]?.ToString()?.Trim() ?? DefaultClassName;
    }

    public static int GetDllVersion(JsonObject config)
    {
        EnsureDefaults(config);
        return config[DllVersionKey]?.GetValue<int>() ?? 0;
    }

    public static string? GetDllRelativePath(JsonObject config) =>
        config[DllRelativePathKey]?.ToString()?.Trim();

    public static string? ResolveDllFullPath(JsonObject config)
    {
        var relative = GetDllRelativePath(config);
        return string.IsNullOrEmpty(relative) ? null : FlowScriptPaths.ResolveDllPath(relative);
    }

    public static bool IsDllAvailable(JsonObject config) =>
        !string.IsNullOrEmpty(ResolveDllFullPath(config));

    public static IReadOnlyList<FlowScriptVariableItem> GetInputs(JsonObject config)
    {
        EnsureDefaults(config);
        return ParseVariableItems(config[ScriptInputsKey] as JsonArray, isOutput: false);
    }

    public static IReadOnlyList<FlowScriptVariableItem> GetOutputs(JsonObject config)
    {
        EnsureDefaults(config);
        return ParseVariableItems(config[ScriptOutputsKey] as JsonArray, isOutput: true);
    }

    public static IReadOnlyList<FlowScriptReferenceItem> GetReferences(JsonObject config)
    {
        EnsureDefaults(config);
        var result = new List<FlowScriptReferenceItem>();
        if (config[ReferencesKey] is not JsonArray items)
            return result;

        foreach (var node in items)
        {
            if (node is not JsonObject obj)
                continue;
            var path = obj["path"]?.ToString()?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(path))
                continue;
            result.Add(new FlowScriptReferenceItem
            {
                Name = obj["name"]?.ToString()?.Trim() ?? Path.GetFileNameWithoutExtension(path),
                Path = path,
            });
        }

        return result;
    }

    public static void SetInputs(JsonObject config, IReadOnlyList<FlowScriptVariableItem> items) =>
        config[ScriptInputsKey] = ToVariableJsonArray(items, isOutput: false);

    public static void SetOutputs(JsonObject config, IReadOnlyList<FlowScriptVariableItem> items)
    {
        config[ScriptOutputsKey] = ToVariableJsonArray(items, isOutput: true);
        SyncDeclaredOutputs(config);
    }

    public static void SetReferences(JsonObject config, IReadOnlyList<FlowScriptReferenceItem> items)
    {
        var array = new JsonArray();
        foreach (var item in items)
        {
            array.Add(new JsonObject
            {
                ["name"] = item.Name,
                ["path"] = item.Path,
            });
        }

        config[ReferencesKey] = array;
    }

    public static void ApplyCompileResult(JsonObject config, FlowScriptCompileResult result)
    {
        if (!result.Success)
            return;

        config[DllVersionKey] = result.Version;
        config[DllRelativePathKey] = result.RelativePath ?? string.Empty;
    }

    public static FlowScriptCompileResult CompileNode(
        JsonObject config,
        string flowId,
        string nodeId)
    {
        EnsureDefaults(config);
        var nextVersion = GetDllVersion(config) + 1;
        var assemblyName = $"FlowScript_{SanitizeId(nodeId)}_v{nextVersion}";
        var result = FlowScriptCompiler.Compile(
            flowId,
            nodeId,
            nextVersion,
            GetScriptSource(config),
            assemblyName,
            GetReferences(config).Select(r => r.Path));

        if (result.Success)
            ApplyCompileResult(config, result);

        return result;
    }

    public static void SyncDeclaredOutputs(JsonObject config)
    {
        var items = GetOutputs(config);
        if (items.Count == 0)
        {
            config.Remove("outputs");
            return;
        }

        var outputs = new JsonArray();
        foreach (var item in items)
        {
            outputs.Add(new JsonObject
            {
                ["key"] = item.Name,
                ["label"] = item.Name,
                ["type"] = ScriptPortValueTypeNames.ToName(item.ValueType),
                ["sourceKey"] = item.SourceKey,
            });
        }

        config["outputs"] = outputs;
    }

    public static FlowScriptVariableItem CreateDefaultInput(int index)
    {
        var name = $"input{index}";
        return new FlowScriptVariableItem
        {
            Key = name,
            Name = name,
            ValueType = ScriptPortValueType.String,
        };
    }

    public static FlowScriptVariableItem CreateDefaultOutput(int index)
    {
        var name = $"output{index}";
        return new FlowScriptVariableItem
        {
            Key = name,
            Name = name,
            SourceKey = $"out_{index}",
            ValueType = ScriptPortValueType.String,
        };
    }

    private static IReadOnlyList<FlowScriptVariableItem> ParseVariableItems(JsonArray? items, bool isOutput)
    {
        var result = new List<FlowScriptVariableItem>();
        if (items == null)
            return result;

        var index = 0;
        foreach (var node in items)
        {
            if (node is not JsonObject obj)
                continue;
            index++;
            var name = obj["name"]?.ToString()?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                var legacyKey = obj["key"]?.ToString()?.Trim();
                name = !string.IsNullOrEmpty(legacyKey)
                    ? legacyKey
                    : isOutput ? $"output{index}" : $"input{index}";
            }

            var sourceKey = obj["sourceKey"]?.ToString()?.Trim();
            if (isOutput && string.IsNullOrEmpty(sourceKey))
                sourceKey = $"out_{index}";

            result.Add(new FlowScriptVariableItem
            {
                Key = name,
                Name = name,
                ValueType = ScriptPortValueTypeNames.FromName(obj["type"]?.ToString()),
                SourceKey = sourceKey ?? string.Empty,
            });
        }

        return result;
    }

    private static JsonArray ToVariableJsonArray(IReadOnlyList<FlowScriptVariableItem> items, bool isOutput)
    {
        var array = new JsonArray();
        var usedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var name = string.IsNullOrWhiteSpace(item.Name) ? item.Key.Trim() : item.Name.Trim();
            if (string.IsNullOrEmpty(name))
                name = isOutput ? $"output{array.Count + 1}" : $"input{array.Count + 1}";

            var sourceKey = item.SourceKey;
            if (isOutput && string.IsNullOrWhiteSpace(sourceKey))
                sourceKey = NextSourceKey(usedKeys);

            var obj = new JsonObject
            {
                ["key"] = name,
                ["name"] = name,
                ["type"] = ScriptPortValueTypeNames.ToName(item.ValueType),
            };
            if (isOutput)
                obj["sourceKey"] = sourceKey;
            array.Add(obj);
        }

        return array;
    }

    private static string NextKey(bool isOutput, ISet<string> used)
    {
        for (var i = 1; i <= 999; i++)
        {
            var candidate = isOutput ? $"输出{i}" : $"输入{i}";
            if (used.Add(candidate))
                return candidate;
        }

        return Guid.NewGuid().ToString("N")[..8];
    }

    private static string NextSourceKey(ISet<string> used)
    {
        for (var i = 1; i <= 999; i++)
        {
            var candidate = $"out_{i}";
            if (!used.Contains(candidate))
                return candidate;
        }

        return $"out_{Guid.NewGuid():N}"[..8];
    }

    private static string SanitizeId(string id)
    {
        var chars = id.Where(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-').ToArray();
        return chars.Length == 0 ? "node" : new string(chars);
    }
}
