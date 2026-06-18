using System.Text.Json;
using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Settings;
using AVisionPro.Scripting;

namespace AVisionPro.Flow;

public static class FlowNodePortMap
{
    public static IReadOnlyList<FlowPortEntry> BuildInputEntries(
        FlowGraphNode node,
        FlowGraph graph)
    {
        if (node.NodeType == FlowNodeType.Branch)
            return BuildBranchInputEntries(node, graph);

        var config = ParseConfig(node.Config);
        var entries = new List<FlowPortEntry>();
        foreach (var port in FlowNodeInputBinding.InputPortsForNodeType(config, node.NodeType))
        {
            entries.Add(new FlowPortEntry
            {
                Name = port.Label,
                TypeName = FlowNodeInputBinding.FlowPortValueTypeName(port.ValueType),
                Value = ResolveInputValue(node.NodeType, port, config, graph, node.Id),
            });
        }

        if (node.NodeType == FlowNodeType.CSharpScript)
        {
            FlowScriptConfig.EnsureDefaults(config);
            entries.Add(new FlowPortEntry
            {
                Name = "脚本 DLL",
                TypeName = "file",
                Value = FormatScriptDllStatus(config),
            });
        }

        if (entries.Count == 0)
            return [new FlowPortEntry { Name = "—", TypeName = "—", Value = "暂无输入" }];

        return entries.Select(NormalizeEntry).ToList();
    }

    public static IReadOnlyList<FlowPortEntry> BuildOutputEntries(
        FlowGraphNode node,
        FlowGraph graph)
    {
        var config = ParseConfig(node.Config);
        FlowNodeOutputCollection.EnsureDefaultOutputs(config, node.NodeType);
        if (!FlowNodeInputBinding.FlowNodeProducesOutput(config, node.NodeType))
            return [new FlowPortEntry { Name = "—", TypeName = "—", Value = "本模块无输出" }];

        var entries = new List<FlowPortEntry>();
        foreach (var port in FlowNodeOutputCollection.GetDeclaredOutputEntries(config, node.NodeType))
        {
            var typeName = !string.IsNullOrEmpty(port.PlcDataTypeName)
                ? port.PlcDataTypeName
                : FlowNodeInputBinding.FlowPortValueTypeName(port.ValueType);
            entries.Add(new FlowPortEntry
            {
                Name = $"{port.Label} ({port.Key})",
                TypeName = typeName,
                Value = ResolveOutputValue(node.NodeType, port.SourceKey, config, graph),
            });
        }

        return entries.Select(NormalizeEntry).ToList();
    }

    private static IReadOnlyList<FlowPortEntry> BuildBranchInputEntries(FlowGraphNode node, FlowGraph graph)
    {
        var config = ParseConfig(node.Config);
        var branches = config["branches"] as JsonArray;
        if (branches == null || branches.Count == 0)
            return [new FlowPortEntry { Name = "—", TypeName = "—", Value = "未配置分支条件" }];

        var entries = new List<FlowPortEntry>();
        for (var i = 0; i < branches.Count; i++)
        {
            if (branches[i] is not JsonObject entry)
                continue;

            var index = i + 1;
            entries.Add(new FlowPortEntry
            {
                Name = $"分支{index}.名称",
                TypeName = "string",
                Value = entry["name"]?.ToString() ?? $"分支{index}",
            });
            entries.Add(new FlowPortEntry
            {
                Name = $"分支{index}.输入源",
                TypeName = "node",
                Value = NodeSourceLabel(graph, entry["sourceNodeId"]?.ToString()),
            });
            entries.Add(new FlowPortEntry
            {
                Name = $"分支{index}.运算符",
                TypeName = "string",
                Value = entry["operator"]?.ToString() ?? "==",
            });
            entries.Add(new FlowPortEntry
            {
                Name = $"分支{index}.比较值",
                TypeName = "string",
                Value = entry["compareValue"]?.ToString() ?? string.Empty,
            });
        }

        return entries.Select(NormalizeEntry).ToList();
    }

    private static FlowPortEntry NormalizeEntry(FlowPortEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Value)
            ? new FlowPortEntry { Name = entry.Name, TypeName = entry.TypeName, Value = "—" }
            : entry;

    private static string ResolveInputValue(
        FlowNodeType type,
        FlowInputPortDef port,
        JsonObject config,
        FlowGraph graph,
        string nodeId)
    {
        if (FlowNodeInputBinding.BindableInputPorts(config, type).Any(p => p.Key == port.Key))
            return FlowNodeInputBinding.DescribeInputBinding(config, port.Key, type);

        return port.Key switch
        {
            "readPlcItems" => FormatReadPlcItems(config),
            "variableId" => PlcVarLabel(config["variableId"]?.ToString()),
            "serverId" => VisionServerLabel(config["serverId"]?.ToString()),
            "varName" => config["varName"]?.ToString() ?? string.Empty,
            "valueType" => config["valueType"]?.ToString() ?? string.Empty,
            "serialPortId" => SerialPortLabel(config["serialPortId"]?.ToString()),
            "speed" => config["speed"]?.ToString() ?? "100",
            "windowIndex" => ((config["windowIndex"]?.GetValue<int>() ?? 0) + 1).ToString(),
            "sourceNodeId" => NodeSourceLabel(graph, config["sourceNodeId"]?.ToString()),
            "boolSourceNodeId" => NodeSourceLabel(graph, config["boolSourceNodeId"]?.ToString()),
            "saveFolder" => config["saveFolder"]?.ToString() ?? string.Empty,
            _ => config[port.Key]?.ToString() ?? string.Empty,
        };
    }

    private static string ResolveOutputValue(
        FlowNodeType type,
        string key,
        JsonObject config,
        FlowGraph graph)
    {
        return key switch
        {
            "variableId" => config["variableId"]?.ToString() ?? string.Empty,
            "varName" when type == FlowNodeType.ReadImage => config["varName"]?.ToString() ?? "image",
            "varName" => config["varName"]?.ToString() ?? string.Empty,
            "valueType" => config["valueType"]?.ToString() ?? string.Empty,
            "status" when type == FlowNodeType.VisionProcess => "completed",
            "windowIndex" => config["windowIndex"]?.ToString() ?? "0",
            "value" when type == FlowNodeType.Delay => config["delayMs"]?.ToString() ?? "500",
            "value" when type == FlowNodeType.HomeAngle => "0",
            _ when FlowReadPlcConfig.IsReadPlcSourceKey(key) =>
                PlcVarLabel(key[FlowReadPlcConfig.SourceKeyPrefix.Length..]),
            _ => config[key]?.ToString() ?? string.Empty,
        };
    }

    private static string FormatScriptDllStatus(JsonObject config)
    {
        var version = FlowScriptConfig.GetDllVersion(config);
        var relative = FlowScriptConfig.GetDllRelativePath(config);
        if (FlowScriptConfig.IsDllAvailable(config))
            return $"v{version} ({relative})";

        return version > 0 ? $"v{version}（文件缺失）" : "未编译";
    }

    private static string NodeSourceLabel(FlowGraph graph, string? sourceId)
    {
        if (string.IsNullOrEmpty(sourceId))
            return "—";

        var source = graph.Nodes.FirstOrDefault(n => n.Id == sourceId);
        return source == null
            ? sourceId
            : $"{FlowNodeTypeNames.GetName(source.NodeType)} · {source.Title}";
    }

    private static JsonObject ParseConfig(JsonElement config) =>
        config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(config.GetRawText())!.AsObject()
            : new JsonObject();

    private static string PlcVarLabel(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return "未配置";
        return AppSettings.Instance.PlcVariables.FirstOrDefault(v => v.Id == id)?.Name ?? id;
    }

    private static string FormatReadPlcItems(JsonObject config)
    {
        var items = FlowReadPlcConfig.GetReadItems(config);
        if (items.Count == 0)
            return "未配置";

        return string.Join("、", items.Select(item =>
            $"{item.Name}({PlcVarLabel(item.VariableId)})"));
    }

    private static string VisionServerLabel(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return "未选择";
        return AppSettings.Instance.ServerById(id)?.DisplayText ?? id;
    }

    private static string SerialPortLabel(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return "未选择";
        return AppSettings.Instance.SerialPortById(id)?.DisplayText ?? id;
    }
}
