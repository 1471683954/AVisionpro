using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;
using AVisionPro.Scripting;

namespace AVisionPro.Flow;

public sealed class FlowDeclaredOutputEntry
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public FlowPortValueType ValueType { get; init; } = FlowPortValueType.String;
    public string SourceKey { get; init; } = string.Empty;
    public string? PlcDataTypeName { get; init; }
}

public static class FlowNodeOutputCollection
{
    public static bool FlowNodeProducesOutput(JsonObject config, FlowNodeType type)
    {
        EnsureDefaultOutputs(config, type);
        return ReadOutputsArray(config).Count > 0;
    }

    public static IReadOnlyList<FlowOutputPortDef> GetDeclaredOutputs(JsonObject config, FlowNodeType type)
    {
        EnsureDefaultOutputs(config, type);
        SyncOutputTypesFromTemplate(config, type);
        return ReadOutputsArray(config, type)
            .Select(entry => new FlowOutputPortDef
            {
                Key = entry.Key,
                Label = entry.Label,
                ValueType = entry.ValueType,
            })
            .ToList();
    }

    public static IReadOnlyList<FlowDeclaredOutputEntry> GetDeclaredOutputEntries(JsonObject config, FlowNodeType type)
    {
        EnsureDefaultOutputs(config, type);
        SyncOutputTypesFromTemplate(config, type);
        return ReadOutputsArray(config, type);
    }

    public static FlowPortValueType OutputPortValueType(JsonObject config, FlowNodeType type, string outputKey)
    {
        EnsureDefaultOutputs(config, type);
        var entry = FindOutputEntry(config, type, outputKey);
        return entry?.ValueType ?? FlowPortValueType.String;
    }

    public static FlowPortValueType OutputPortValueTypeForSourceKey(FlowNodeType type, string sourceKey) =>
        OutputPortValueTypeForSourceKey(new JsonObject(), type, sourceKey);

    public static FlowPortValueType OutputPortValueTypeForSourceKey(JsonObject config, FlowNodeType type, string sourceKey)
    {
        if (type == FlowNodeType.CSharpScript)
        {
            FlowScriptConfig.EnsureDefaults(config);
            var scriptOutput = FlowScriptConfig.GetOutputs(config)
                .FirstOrDefault(item => item.SourceKey == sourceKey);
            if (scriptOutput != null)
                return FlowNodeInputBinding.FlowPortValueTypeFromScript(scriptOutput.ValueType);
        }

        if (type == FlowNodeType.ReadPlc && FlowReadPlcConfig.IsReadPlcSourceKey(sourceKey))
            return FlowReadPlcConfig.OutputValueTypeForSourceKey(sourceKey);

        foreach (var port in FlowNodeInputBinding.OutputPortsForNodeType(type))
        {
            if (port.Key == sourceKey)
                return port.ValueType;
        }

        return FlowPortValueType.String;
    }

    public static string OutputPortLabelForSourceKey(FlowNodeType type, string sourceKey)
    {
        foreach (var port in FlowNodeInputBinding.OutputPortsForNodeType(type))
        {
            if (port.Key == sourceKey)
                return port.Label;
        }

        return sourceKey;
    }

    public static bool IsKnownOutputSourceKey(FlowNodeType type, string sourceKey) =>
        IsKnownOutputSourceKey(new JsonObject(), type, sourceKey);

    public static bool IsKnownOutputSourceKey(JsonObject config, FlowNodeType type, string sourceKey)
    {
        if (type == FlowNodeType.CSharpScript)
        {
            FlowScriptConfig.EnsureDefaults(config);
            return FlowScriptConfig.GetOutputs(config).Any(item => item.SourceKey == sourceKey);
        }

        if (type == FlowNodeType.ReadPlc && FlowReadPlcConfig.IsReadPlcSourceKey(sourceKey))
            return true;

        return FlowNodeInputBinding.OutputPortsForNodeType(type).Any(port => port.Key == sourceKey);
    }

    public static void SyncOutputTypesFromTemplate(JsonObject config, FlowNodeType type)
    {
        if (type == FlowNodeType.CSharpScript)
            return;

        if (config["outputs"] is not JsonArray outputs || outputs.Count == 0)
            return;

        foreach (var node in outputs)
        {
            if (node is not JsonObject item)
                continue;

            var sourceKey = item["sourceKey"]?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(sourceKey))
                continue;

            item["type"] = FlowNodeInputBinding.FlowPortValueTypeName(
                OutputPortValueTypeForSourceKey(config, type, sourceKey));
        }
    }

    public static string ResolveSourceKey(JsonObject config, FlowNodeType type, string outputKey)
    {
        if (string.IsNullOrEmpty(outputKey))
            return "value";

        EnsureDefaultOutputs(config, type);
        var entry = FindOutputEntry(config, type, outputKey);
        if (entry != null)
            return entry.SourceKey;

        return outputKey;
    }

    public static void EnsureDefaultOutputs(JsonObject config, FlowNodeType type)
    {
        if (type == FlowNodeType.ReadPlc)
        {
            FlowReadPlcConfig.MigrateLegacy(config);
            if (FlowReadPlcConfig.GetReadItems(config).Count > 0)
                FlowReadPlcConfig.SyncOutputs(config);
            return;
        }

        if (type == FlowNodeType.CSharpScript)
        {
            FlowScriptConfig.EnsureDefaults(config);
            if (FlowScriptConfig.GetOutputs(config).Count > 0)
                FlowScriptConfig.SyncDeclaredOutputs(config);
            return;
        }

        if (config["outputs"] is JsonArray existingOutputs && existingOutputs.Count > 0)
            return;

        var templatePorts = FlowNodeInputBinding.OutputPortsForNodeType(type);
        if (templatePorts.Count == 0)
            return;

        var outputs = new JsonArray();
        for (var i = 0; i < templatePorts.Count; i++)
        {
            var port = templatePorts[i];
            outputs.Add(CreateOutputJson(
                $"输出{i + 1}",
                port.Label,
                FlowNodeInputBinding.FlowPortValueTypeName(port.ValueType),
                port.Key));
        }

        config["outputs"] = outputs;
        SyncOutputTypesFromTemplate(config, type);
    }

    public static string NextOutputKey(JsonObject config)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in ReadOutputsArray(config))
            used.Add(entry.Key);

        for (var i = 1; i <= 999; i++)
        {
            var candidate = $"输出{i}";
            if (!used.Contains(candidate))
                return candidate;
        }

        return $"输出{Guid.NewGuid():N}"[..8];
    }

    public static FlowDeclaredOutputEntry AddOutputEntry(
        JsonObject config,
        FlowNodeType nodeType,
        string sourceKey,
        string? label = null)
    {
        if (!IsKnownOutputSourceKey(config, nodeType, sourceKey))
            throw new InvalidOperationException($"模块未定义输出字段: {sourceKey}");

        var resolvedType = OutputPortValueTypeForSourceKey(config, nodeType, sourceKey);
        var resolvedLabel = string.IsNullOrWhiteSpace(label)
            ? OutputPortLabelForSourceKey(nodeType, sourceKey)
            : label.Trim();
        var entry = new FlowDeclaredOutputEntry
        {
            Key = NextOutputKey(config),
            Label = resolvedLabel,
            ValueType = resolvedType,
            SourceKey = sourceKey,
        };

        var outputs = config["outputs"] as JsonArray ?? new JsonArray();
        outputs.Add(CreateOutputJson(entry.Key, entry.Label, FlowNodeInputBinding.FlowPortValueTypeName(entry.ValueType), entry.SourceKey));
        config["outputs"] = outputs;
        return entry;
    }

    public static void RemoveOutputEntry(JsonObject config, string key)
    {
        if (config["outputs"] is not JsonArray outputs)
            return;

        for (var i = outputs.Count - 1; i >= 0; i--)
        {
            if (outputs[i] is not JsonObject item)
                continue;
            if (item["key"]?.ToString() == key)
                outputs.RemoveAt(i);
        }

        if (outputs.Count == 0)
            config.Remove("outputs");
    }

    public static void SaveOutputsToConfig(JsonObject config, FlowNodeType nodeType, IReadOnlyList<FlowDeclaredOutputEntry> entries)
    {
        if (entries.Count == 0)
        {
            config.Remove("outputs");
            return;
        }

        var outputs = new JsonArray();
        foreach (var entry in entries)
        {
            var valueType = OutputPortValueTypeForSourceKey(nodeType, entry.SourceKey);
            outputs.Add(CreateOutputJson(
                entry.Key,
                entry.Label,
                FlowNodeInputBinding.FlowPortValueTypeName(valueType),
                entry.SourceKey));
        }

        config["outputs"] = outputs;
    }

    public static FlowPortValueType FlowPortValueTypeFromName(string? typeName) => typeName switch
    {
        "Bool" => FlowPortValueType.Bool,
        "Int" or "Int16" or "Int32" => FlowPortValueType.Int,
        "Float" => FlowPortValueType.Float,
        _ => FlowPortValueType.String,
    };

    public static bool HasRegisteredSourceKey(JsonObject config, string sourceKey) =>
        ReadOutputsArray(config).Any(entry => entry.SourceKey == sourceKey);

    public static FlowDeclaredOutputEntry? FindOutputEntryForBinding(JsonObject config, FlowNodeType type, string outputKey)
    {
        EnsureDefaultOutputs(config, type);
        return FindOutputEntry(config, type, outputKey);
    }

    public static string NormalizeBindingOutputKey(JsonObject config, FlowNodeType type, string outputKey)
    {
        if (string.IsNullOrEmpty(outputKey))
            return outputKey;

        EnsureDefaultOutputs(config, type);
        var entry = FindOutputEntry(config, type, outputKey);
        return entry?.Key ?? outputKey;
    }

    private static JsonObject CreateOutputJson(string key, string label, string type, string sourceKey) => new()
    {
        ["key"] = key,
        ["label"] = label,
        ["type"] = type,
        ["sourceKey"] = sourceKey,
    };

    private static List<FlowDeclaredOutputEntry> ReadOutputsArray(JsonObject config)
    {
        var entries = new List<FlowDeclaredOutputEntry>();
        if (config["outputs"] is not JsonArray outputs)
            return entries;

        foreach (var node in outputs)
        {
            if (node is not JsonObject item)
                continue;

            var key = item["key"]?.ToString() ?? string.Empty;
            var sourceKey = item["sourceKey"]?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(sourceKey))
                continue;

            entries.Add(new FlowDeclaredOutputEntry
            {
                Key = key,
                Label = item["label"]?.ToString() ?? key,
                ValueType = FlowPortValueTypeFromName(item["type"]?.ToString()),
                SourceKey = sourceKey,
                PlcDataTypeName = item["plcDataType"]?.ToString(),
            });
        }

        return entries;
    }

    private static List<FlowDeclaredOutputEntry> ReadOutputsArray(JsonObject config, FlowNodeType type)
    {
        var entries = ReadOutputsArray(config);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            entries[i] = new FlowDeclaredOutputEntry
            {
                Key = entry.Key,
                Label = entry.Label,
                SourceKey = entry.SourceKey,
                ValueType = OutputPortValueTypeForSourceKey(config, type, entry.SourceKey),
                PlcDataTypeName = type == FlowNodeType.ReadPlc && FlowReadPlcConfig.IsReadPlcSourceKey(entry.SourceKey)
                    ? FlowReadPlcConfig.PlcDataTypeNameForVariable(
                        FlowReadPlcConfig.VariableIdFromSourceKey(entry.SourceKey) ?? string.Empty)
                    : entry.PlcDataTypeName,
            };
        }

        return entries;
    }

    private static FlowDeclaredOutputEntry? FindOutputEntry(JsonObject config, FlowNodeType type, string outputKey)
    {
        if (type == FlowNodeType.ReadPlc
            && FlowReadPlcConfig.TryResolveOutputKey(config, outputKey, out var resolvedKey))
        {
            outputKey = resolvedKey;
        }

        foreach (var entry in ReadOutputsArray(config, type))
        {
            if (entry.Key == outputKey || entry.SourceKey == outputKey)
                return entry;
        }

        return null;
    }

    private static FlowDeclaredOutputEntry? FindOutputEntry(JsonObject config, string outputKey)
    {
        foreach (var entry in ReadOutputsArray(config))
        {
            if (entry.Key == outputKey || entry.SourceKey == outputKey)
                return entry;
        }

        return null;
    }
}
