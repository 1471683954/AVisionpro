using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.Flow;

public sealed class FlowReadPlcItem
{
    public string OutputKey { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string VariableId { get; init; } = string.Empty;
}

public static class FlowReadPlcConfig
{
    public const string ReadItemsKey = "readPlcItems";
    public const string SourceKeyPrefix = "plc_";
    private static readonly Regex LegacyOutputKeyPattern = new(@"^输出(\d+)$", RegexOptions.Compiled);

    public static string SourceKeyForVariable(string variableId) => $"{SourceKeyPrefix}{variableId}";

    public static void MigrateLegacy(JsonObject config)
    {
        if (config[ReadItemsKey] is not JsonArray items || items.Count == 0)
        {
            var legacyId = config["variableId"]?.ToString()?.Trim();
            if (string.IsNullOrEmpty(legacyId))
                return;

            var name = DefaultNameForVariable(legacyId);
            config[ReadItemsKey] = new JsonArray
            {
                CreateItemJson(name, legacyId),
            };
            return;
        }

        var migrated = new JsonArray();
        foreach (var node in items)
        {
            if (node is JsonObject obj)
            {
                var variableId = obj["variableId"]?.ToString()?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(variableId))
                    continue;

                var name = obj["name"]?.ToString()?.Trim();
                if (string.IsNullOrEmpty(name))
                    name = DefaultNameForVariable(variableId);

                migrated.Add(CreateItemJson(name, variableId));
                continue;
            }

            var legacyItemId = node?.ToString()?.Trim();
            if (string.IsNullOrEmpty(legacyItemId))
                continue;

            migrated.Add(CreateItemJson(
                DefaultNameForVariable(legacyItemId),
                legacyItemId));
        }

        if (migrated.Count > 0)
            config[ReadItemsKey] = migrated;
    }

    public static IReadOnlyList<FlowReadPlcItem> GetReadItems(JsonObject config)
    {
        MigrateLegacy(config);
        var result = new List<FlowReadPlcItem>();
        if (config[ReadItemsKey] is not JsonArray items)
            return result;

        foreach (var node in items)
        {
            if (node is not JsonObject obj)
                continue;

            var variableId = obj["variableId"]?.ToString()?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(variableId))
                continue;

            var name = obj["name"]?.ToString()?.Trim();
            if (string.IsNullOrEmpty(name))
                name = DefaultNameForVariable(variableId);

            result.Add(new FlowReadPlcItem
            {
                OutputKey = name,
                Name = name,
                VariableId = variableId,
            });
        }

        return result;
    }

    public static IReadOnlyList<string> GetReadVariableIds(JsonObject config) =>
        GetReadItems(config).Select(item => item.VariableId).ToList();

    public static void SetReadItems(JsonObject config, IReadOnlyList<FlowReadPlcItem> items)
    {
        var array = new JsonArray();
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.VariableId))
                continue;

            var name = string.IsNullOrWhiteSpace(item.Name)
                ? DefaultNameForVariable(item.VariableId.Trim())
                : item.Name.Trim();
            if (!usedNames.Add(name))
                continue;

            array.Add(CreateItemJson(name, item.VariableId.Trim()));
        }

        if (array.Count == 0)
            config.Remove(ReadItemsKey);
        else
            config[ReadItemsKey] = array;

        config.Remove("variableId");
        SyncOutputs(config);
    }

    public static FlowReadPlcItem CreateDefaultItem() => new()
    {
        OutputKey = string.Empty,
        Name = string.Empty,
        VariableId = string.Empty,
    };

    public static void SyncOutputs(JsonObject config)
    {
        var items = GetReadItems(config);
        if (items.Count == 0)
        {
            config.Remove("outputs");
            return;
        }

        var outputs = new JsonArray();
        foreach (var item in items)
        {
            var entry = AppSettings.Instance.FindPlcVariable(item.VariableId);
            var plcDataType = entry != null
                ? PlcVariableEntry.DataTypeDisplayName(entry.DataType)
                : PlcVariableEntry.DataTypeDisplayName(PlcDataType.String);
            var valueType = OutputValueTypeForVariable(item.VariableId);
            outputs.Add(new JsonObject
            {
                ["key"] = item.Name,
                ["label"] = item.Name,
                ["type"] = FlowNodeInputBinding.FlowPortValueTypeName(valueType),
                ["plcDataType"] = plcDataType,
                ["sourceKey"] = SourceKeyForVariable(item.VariableId),
            });
        }

        config["outputs"] = outputs;
    }

    /// <summary>按 PLC 变量数据类型规范化读值字符串。</summary>
    public static string NormalizeReadValue(PlcVariableEntry entry, string rawValue)
    {
        return entry.DataType switch
        {
            PlcDataType.Int32 => int.TryParse(rawValue, out var i32) ? i32.ToString() : "0",
            PlcDataType.Float => float.TryParse(rawValue, out var f) ? f.ToString("G") : "0",
            PlcDataType.Bool => rawValue.Trim().ToLowerInvariant() is "1" or "true" or "on" or "yes"
                ? "true"
                : "false",
            PlcDataType.String => rawValue,
            _ => short.TryParse(rawValue, out var i16) ? i16.ToString() : "0",
        };
    }

    public static string PlcDataTypeNameForVariable(string variableId)
    {
        var entry = AppSettings.Instance.FindPlcVariable(variableId);
        return entry == null
            ? PlcVariableEntry.DataTypeDisplayName(PlcDataType.String)
            : PlcVariableEntry.DataTypeDisplayName(entry.DataType);
    }

    public static void SyncAllNodeOutputs(FlowGraph graph)
    {
        foreach (var node in graph.Nodes)
        {
            if ((FlowNodeType)node.Type != FlowNodeType.ReadPlc)
                continue;

            var config = JsonNode.Parse(node.Config.GetRawText())!.AsObject();
            MigrateLegacy(config);
            if (GetReadItems(config).Count == 0)
                continue;

            SyncOutputs(config);
            node.Config = JsonSerializer.SerializeToElement(config);
        }
    }

    public static bool IsReadPlcSourceKey(string sourceKey) =>
        sourceKey.StartsWith(SourceKeyPrefix, StringComparison.Ordinal);

    public static string? VariableIdFromSourceKey(string sourceKey) =>
        IsReadPlcSourceKey(sourceKey) ? sourceKey[SourceKeyPrefix.Length..] : null;

    public static FlowPortValueType OutputValueTypeForVariable(string variableId)
    {
        var entry = AppSettings.Instance.FindPlcVariable(variableId);
        return entry == null
            ? FlowPortValueType.String
            : FlowNodeInputBinding.FlowPortValueTypeFromPlc(entry.DataType);
    }

    public static FlowPortValueType OutputValueTypeForSourceKey(string sourceKey)
    {
        var variableId = VariableIdFromSourceKey(sourceKey);
        return string.IsNullOrEmpty(variableId)
            ? FlowPortValueType.String
            : OutputValueTypeForVariable(variableId);
    }

    public static bool TryResolveOutputKey(JsonObject config, string outputKey, out string resolvedKey)
    {
        resolvedKey = outputKey;
        if (string.IsNullOrEmpty(outputKey))
            return false;

        var items = GetReadItems(config);
        foreach (var item in items)
        {
            if (string.Equals(item.Name, outputKey, StringComparison.Ordinal)
                || string.Equals(item.OutputKey, outputKey, StringComparison.Ordinal))
            {
                resolvedKey = item.Name;
                return true;
            }
        }

        if (TryParseLegacyOutputIndex(outputKey, out var index)
            && index >= 1
            && index <= items.Count)
        {
            resolvedKey = items[index - 1].Name;
            return true;
        }

        return false;
    }

    private static JsonObject CreateItemJson(string name, string variableId) => new()
    {
        ["name"] = name,
        ["variableId"] = variableId,
    };

    private static string DefaultNameForVariable(string variableId)
    {
        var entry = AppSettings.Instance.FindPlcVariable(variableId);
        return entry?.Name ?? variableId;
    }

    private static bool TryParseLegacyOutputIndex(string outputKey, out int index)
    {
        index = 0;
        var match = LegacyOutputKeyPattern.Match(outputKey);
        return match.Success && int.TryParse(match.Groups[1].Value, out index);
    }
}
