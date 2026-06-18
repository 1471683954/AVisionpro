using System.Text.Json;
using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Scripting;

namespace AVisionPro.Flow;

public enum FlowPortValueType
{
    Bool = 0,
    Int,
    Float,
    String,
}

public enum FlowInputBindMode
{
    Fixed = 0,
    Upstream,
    Global,
}

public sealed class FlowInputPortDef
{
    public string Key { get; init; } = string.Empty;
    public FlowPortValueType ValueType { get; init; } = FlowPortValueType.String;
    public string Label { get; init; } = string.Empty;
}

public sealed class FlowOutputPortDef
{
    public string Key { get; init; } = string.Empty;
    public FlowPortValueType ValueType { get; init; } = FlowPortValueType.String;
    public string Label { get; init; } = string.Empty;
}

public static class FlowNodeInputBinding
{
    public static string FlowPortValueTypeName(FlowPortValueType type) => type switch
    {
        FlowPortValueType.Bool => "Bool",
        FlowPortValueType.Int => "Int",
        FlowPortValueType.Float => "Float",
        _ => "String",
    };

    public static FlowPortValueType FlowPortValueTypeFromGlobal(GlobalVariableType type) => type switch
    {
        GlobalVariableType.Bool => FlowPortValueType.Bool,
        GlobalVariableType.Int => FlowPortValueType.Int,
        GlobalVariableType.Float => FlowPortValueType.Float,
        _ => FlowPortValueType.String,
    };

    public static FlowPortValueType FlowPortValueTypeFromPlc(PlcDataType type) => type switch
    {
        PlcDataType.Int16 or PlcDataType.Int32 => FlowPortValueType.Int,
        PlcDataType.Float => FlowPortValueType.Float,
        PlcDataType.Bool => FlowPortValueType.Bool,
        _ => FlowPortValueType.String,
    };

    public static FlowPortValueType FlowPortValueTypeFromScript(ScriptPortValueType type) => type switch
    {
        ScriptPortValueType.Bool => FlowPortValueType.Bool,
        ScriptPortValueType.Byte or ScriptPortValueType.SByte or ScriptPortValueType.Int16
            or ScriptPortValueType.UInt16 or ScriptPortValueType.Int32 or ScriptPortValueType.UInt32
            or ScriptPortValueType.Int64 or ScriptPortValueType.UInt64 => FlowPortValueType.Int,
        ScriptPortValueType.Float or ScriptPortValueType.Double or ScriptPortValueType.Decimal => FlowPortValueType.Float,
        _ => FlowPortValueType.String,
    };

    public static ScriptPortValueType FlowPortValueTypeToScript(FlowPortValueType type) => type switch
    {
        FlowPortValueType.Bool => ScriptPortValueType.Bool,
        FlowPortValueType.Int => ScriptPortValueType.Int32,
        FlowPortValueType.Float => ScriptPortValueType.Float,
        _ => ScriptPortValueType.String,
    };

    public static bool FlowPortValueTypesCompatible(FlowPortValueType expected, FlowPortValueType actual) =>
        expected == actual;

    public static bool ValidateBindingTypes(
        FlowPortValueType expectedType,
        JsonObject binding,
        Func<string, FlowGraphNode?> findNode,
        out string? errorMessage)
    {
        errorMessage = null;
        if (binding.Count == 0)
            return true;

        var mode = InputBindModeFromString(binding["mode"]?.ToString());
        if (mode == FlowInputBindMode.Global)
        {
            var globalVarId = binding["globalVarId"]?.ToString() ?? string.Empty;
            var entry = AppSettings.Instance.GlobalVariableById(globalVarId);
            if (entry == null)
            {
                errorMessage = "全局变量不存在";
                return false;
            }

            var globalType = FlowPortValueTypeFromGlobal(entry.DataType);
            if (!FlowPortValueTypesCompatible(expectedType, globalType))
            {
                errorMessage =
                    $"全局变量类型 {FlowPortValueTypeName(globalType)} 与输入类型 {FlowPortValueTypeName(expectedType)} 不匹配";
                return false;
            }

            return true;
        }

        if (mode != FlowInputBindMode.Upstream)
            return true;

        var sourceNodeId = binding["sourceNodeId"]?.ToString() ?? string.Empty;
        var outputKey = binding["outputKey"]?.ToString() ?? "value";
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            errorMessage = "未选择上游模块";
            return false;
        }

        var sourceNode = findNode(sourceNodeId);
        if (sourceNode == null)
        {
            errorMessage = "上游节点不存在";
            return false;
        }

        var sourceConfig = sourceNode.Config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(sourceNode.Config.GetRawText())!.AsObject()
            : new JsonObject();
        var declared = FlowNodeOutputCollection.FindOutputEntryForBinding(
            sourceConfig, sourceNode.NodeType, outputKey);
        if (declared == null)
        {
            errorMessage = $"上游节点未登记输出 {outputKey}";
            return false;
        }

        if (!FlowPortValueTypesCompatible(expectedType, declared.ValueType))
        {
            errorMessage =
                $"上游输出 {declared.Label}({FlowPortValueTypeName(declared.ValueType)}) 与输入类型 {FlowPortValueTypeName(expectedType)} 不匹配";
            return false;
        }

        return true;
    }

    public static IReadOnlyList<FlowInputPortDef> BindableInputPorts(JsonObject config, FlowNodeType type)
    {
        if (type == FlowNodeType.CSharpScript)
        {
            FlowScriptConfig.EnsureDefaults(config);
            return FlowScriptConfig.GetInputs(config)
                .Select(input => new FlowInputPortDef
                {
                    Key = input.Key,
                    Label = string.IsNullOrEmpty(input.Name) ? input.Key : input.Name,
                    ValueType = FlowPortValueTypeFromScript(input.ValueType),
                })
                .ToList();
        }

        return BindableInputPorts(type);
    }

    public static IReadOnlyList<FlowInputPortDef> BindableInputPorts(FlowNodeType type)
    {
        var ports = new List<FlowInputPortDef>();
        switch (type)
        {
            case FlowNodeType.WritePlc:
            case FlowNodeType.WriteVisionVar:
                ports.Add(new FlowInputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "写入值" });
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                ports.Add(new FlowInputPortDef { Key = "angle", ValueType = FlowPortValueType.Float, Label = "角度" });
                break;
            case FlowNodeType.Delay:
                ports.Add(new FlowInputPortDef { Key = "delayMs", ValueType = FlowPortValueType.Int, Label = "延时(ms)" });
                break;
        }

        return ports;
    }

    public static IReadOnlyList<FlowInputPortDef> InputPortsForNodeType(FlowNodeType type) =>
        InputPortsForNodeType(new JsonObject(), type);

    public static IReadOnlyList<FlowInputPortDef> InputPortsForNodeType(JsonObject config, FlowNodeType type)
    {
        if (type == FlowNodeType.CSharpScript)
            return BindableInputPorts(config, type);

        var ports = new List<FlowInputPortDef>();
        void Add(string key, FlowPortValueType valueType, string label) =>
            ports.Add(new FlowInputPortDef { Key = key, ValueType = valueType, Label = label });

        switch (type)
        {
            case FlowNodeType.ReadPlc:
                Add("readPlcItems", FlowPortValueType.String, "PLC 变量");
                break;
            case FlowNodeType.WritePlc:
                Add("variableId", FlowPortValueType.String, "PLC 变量");
                break;
            case FlowNodeType.ReadImage:
                Add("varName", FlowPortValueType.String, "图像变量名");
                break;
            case FlowNodeType.VisionProcess:
                Add("serverId", FlowPortValueType.String, "视觉服务器");
                break;
            case FlowNodeType.ReadVisionVar:
            case FlowNodeType.WriteVisionVar:
                Add("serverId", FlowPortValueType.String, "视觉服务器");
                Add("varName", FlowPortValueType.String, "变量名");
                Add("valueType", FlowPortValueType.String, "变量类型");
                break;
            case FlowNodeType.DisplayView:
                Add("sourceNodeId", FlowPortValueType.String, "图像源节点");
                Add("boolSourceNodeId", FlowPortValueType.Bool, "OK/NG 源节点");
                Add("windowIndex", FlowPortValueType.Int, "窗口序号");
                break;
            case FlowNodeType.SaveImage:
                Add("sourceNodeId", FlowPortValueType.String, "图像源节点");
                Add("saveFolder", FlowPortValueType.String, "保存目录");
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                Add("serialPortId", FlowPortValueType.String, "串口");
                Add("speed", FlowPortValueType.Float, "速度");
                break;
        }

        foreach (var bindable in BindableInputPorts(type))
        {
            if (ports.All(port => port.Key != bindable.Key))
                ports.Add(bindable);
        }

        return ports;
    }

    public static string FormatPortLabel(FlowInputPortDef port) =>
        $"{port.Label} ({FlowPortValueTypeName(port.ValueType)})";

    public static string FormatPortLabel(FlowOutputPortDef port) =>
        $"{port.Label} ({FlowPortValueTypeName(port.ValueType)})";

    public static bool FlowNodeProducesOutput(FlowNodeType type) =>
        OutputPortsForNodeType(type).Count > 0;

    public static bool FlowNodeProducesOutput(JsonObject config, FlowNodeType type) =>
        FlowNodeOutputCollection.FlowNodeProducesOutput(config, type);

    public static IReadOnlyList<FlowOutputPortDef> OutputPortsForNodeType(FlowNodeType type)
    {
        var ports = new List<FlowOutputPortDef>();
        switch (type)
        {
            case FlowNodeType.ReadPlc:
                break;
            case FlowNodeType.WritePlc:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "写入值" });
                break;
            case FlowNodeType.ReadVisionVar:
            case FlowNodeType.ReadImage:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "变量值" });
                ports.Add(new FlowOutputPortDef { Key = "varName", ValueType = FlowPortValueType.String, Label = "变量名" });
                break;
            case FlowNodeType.VisionProcess:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "处理结果" });
                break;
            case FlowNodeType.DisplayView:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "显示变量" });
                ports.Add(new FlowOutputPortDef { Key = "result", ValueType = FlowPortValueType.Bool, Label = "OK/NG" });
                break;
            case FlowNodeType.WriteVisionVar:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "写入值" });
                break;
            case FlowNodeType.Delay:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.Int, Label = "延时(ms)" });
                break;
            case FlowNodeType.Branch:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "命中分支" });
                ports.Add(new FlowOutputPortDef { Key = "branchIndex", ValueType = FlowPortValueType.Int, Label = "分支序号" });
                ports.Add(new FlowOutputPortDef { Key = "branchName", ValueType = FlowPortValueType.String, Label = "分支名称" });
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.Float, Label = "目标角度" });
                break;
            case FlowNodeType.SaveImage:
                ports.Add(new FlowOutputPortDef { Key = "value", ValueType = FlowPortValueType.String, Label = "保存路径" });
                ports.Add(new FlowOutputPortDef { Key = "path", ValueType = FlowPortValueType.String, Label = "路径" });
                break;
            case FlowNodeType.CSharpScript:
                break;
        }

        return ports;
    }

    public static FlowPortValueType OutputPortValueType(FlowNodeType nodeType, string outputKey) =>
        OutputPortValueType(new JsonObject(), nodeType, outputKey);

    public static FlowPortValueType OutputPortValueType(JsonObject config, FlowNodeType nodeType, string outputKey) =>
        FlowNodeOutputCollection.OutputPortValueType(config, nodeType, outputKey);

    public static FlowInputBindMode InputBindModeFromString(string? text) => text switch
    {
        "upstream" => FlowInputBindMode.Upstream,
        "global" => FlowInputBindMode.Global,
        _ => FlowInputBindMode.Fixed,
    };

    public static string InputBindModeToString(FlowInputBindMode mode) => mode switch
    {
        FlowInputBindMode.Upstream => "upstream",
        FlowInputBindMode.Global => "global",
        _ => "fixed",
    };

    public static JsonObject InputBindingForKey(JsonObject config, string inputKey)
    {
        if (config["inputBindings"] is JsonObject bindings
            && bindings[inputKey] is JsonObject binding)
            return binding;
        return new JsonObject();
    }

    public static void SetInputBinding(JsonObject config, string inputKey, JsonObject? binding)
    {
        var bindings = config["inputBindings"] as JsonObject ?? new JsonObject();
        if (binding == null || binding.Count == 0)
            bindings.Remove(inputKey);
        else
            bindings[inputKey] = binding;

        if (bindings.Count == 0)
            config.Remove("inputBindings");
        else
            config["inputBindings"] = bindings;
    }

    public static JsonObject MakeFixedInputBinding(string value) => new()
    {
        ["mode"] = InputBindModeToString(FlowInputBindMode.Fixed),
        ["fixedValue"] = value,
    };

    public static JsonObject MakeUpstreamInputBinding(string sourceNodeId, string outputKey) => new()
    {
        ["mode"] = InputBindModeToString(FlowInputBindMode.Upstream),
        ["sourceNodeId"] = sourceNodeId,
        ["outputKey"] = string.IsNullOrEmpty(outputKey) ? "value" : outputKey,
    };

    public static JsonObject MakeGlobalInputBinding(string globalVarId) => new()
    {
        ["mode"] = InputBindModeToString(FlowInputBindMode.Global),
        ["globalVarId"] = globalVarId,
    };

    public static bool IsValidPredecessorBinding(
        string nodeId,
        string sourceNodeId,
        IReadOnlyDictionary<string, List<string>> predecessors)
    {
        if (string.IsNullOrEmpty(nodeId) || string.IsNullOrEmpty(sourceNodeId) || nodeId == sourceNodeId)
            return false;

        var visited = new HashSet<string>();
        var queue = predecessors.TryGetValue(nodeId, out var initial) ? new Queue<string>(initial) : new Queue<string>();
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == sourceNodeId)
                return true;
            if (!visited.Add(current))
                continue;
            if (predecessors.TryGetValue(current, out var preds))
            {
                foreach (var pred in preds)
                    queue.Enqueue(pred);
            }
        }

        return false;
    }

    public static void MigrateLegacyInputBindings(FlowNodeType type, JsonObject config)
    {
        if (config["inputBindings"] is JsonObject bindings && bindings.Count > 0)
            return;

        switch (type)
        {
            case FlowNodeType.WritePlc:
            case FlowNodeType.WriteVisionVar:
                if (config["value"] != null)
                    SetInputBinding(config, "value", MakeFixedInputBinding(config["value"]?.ToString() ?? string.Empty));
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                var sourceId = config["sourceNodeId"]?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(sourceId))
                    SetInputBinding(config, "angle", MakeUpstreamInputBinding(sourceId, "value"));
                else if (config["angle"] != null)
                    SetInputBinding(config, "angle", MakeFixedInputBinding(config["angle"]?.GetValue<double>().ToString() ?? "0"));
                break;
            case FlowNodeType.Delay:
                if (config["delayMs"] != null)
                    SetInputBinding(config, "delayMs", MakeFixedInputBinding(config["delayMs"]?.GetValue<int>().ToString() ?? "500"));
                break;
        }
    }

    public static string ResolveInputBindingValue(
        JsonObject config,
        string inputKey,
        FlowPortValueType expectedType,
        string nodeId,
        IReadOnlyDictionary<string, RuntimeFlowNode> nodes,
        IReadOnlyDictionary<string, List<string>> predecessors,
        IReadOnlyDictionary<string, object?> context,
        out bool ok,
        out string? errorMessage)
    {
        ok = false;
        errorMessage = null;

        var workingConfig = JsonNode.Parse(config.ToJsonString())!.AsObject();
        var nodeType = FlowNodeType.Delay;
        if (!string.IsNullOrEmpty(nodeId) && nodes.TryGetValue(nodeId, out var runtimeNode))
            nodeType = runtimeNode.Type;

        MigrateLegacyInputBindings(nodeType, workingConfig);
        var binding = InputBindingForKey(workingConfig, inputKey);

        if (binding.Count == 0)
        {
            if (inputKey == "value" && workingConfig["value"] != null)
            {
                ok = true;
                return workingConfig["value"]?.ToString() ?? string.Empty;
            }

            if (inputKey == "angle" && workingConfig["angle"] != null)
            {
                ok = true;
                return workingConfig["angle"]?.GetValue<double>().ToString() ?? "0";
            }

            if (inputKey == "delayMs" && workingConfig["delayMs"] != null)
            {
                ok = true;
                return workingConfig["delayMs"]?.GetValue<int>().ToString() ?? "500";
            }

            errorMessage = $"输入 {inputKey} 未配置绑定";
            return string.Empty;
        }

        var mode = InputBindModeFromString(binding["mode"]?.ToString());

        if (mode == FlowInputBindMode.Fixed)
        {
            var value = binding["fixedValue"]?.ToString() ?? string.Empty;
            var globalType = GlobalTypeFromPortType(expectedType);
            if (!GlobalVariableValidation.Validate(globalType, value, out errorMessage))
                return string.Empty;

            ok = true;
            return GlobalVariableValidation.Normalize(globalType, value);
        }

        if (mode == FlowInputBindMode.Global)
        {
            var globalVarId = binding["globalVarId"]?.ToString() ?? string.Empty;
            var entry = AppSettings.Instance.GlobalVariableById(globalVarId);
            if (entry == null)
            {
                errorMessage = "全局变量不存在";
                return string.Empty;
            }

            var globalType = FlowPortValueTypeFromGlobal(entry.DataType);
            if (!FlowPortValueTypesCompatible(expectedType, globalType))
            {
                errorMessage = $"全局变量类型 {FlowPortValueTypeName(globalType)} 与输入类型 {FlowPortValueTypeName(expectedType)} 不匹配";
                return string.Empty;
            }

            ok = true;
            return entry.Value;
        }

        var sourceNodeId = binding["sourceNodeId"]?.ToString() ?? string.Empty;
        var outputKey = binding["outputKey"]?.ToString() ?? "value";
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            errorMessage = "未选择上游节点";
            return string.Empty;
        }

        if (!string.IsNullOrEmpty(nodeId) && !IsValidPredecessorBinding(nodeId, sourceNodeId, predecessors))
        {
            errorMessage = "绑定节点不是当前模块的上游前节点";
            return string.Empty;
        }

        if (!nodes.TryGetValue(sourceNodeId, out var sourceNode))
        {
            errorMessage = "上游节点不存在";
            return string.Empty;
        }

        var sourceConfig = sourceNode.Config as JsonObject ?? new JsonObject();
        var declared = FlowNodeOutputCollection.FindOutputEntryForBinding(sourceConfig, sourceNode.Type, outputKey);
        if (declared == null)
        {
            errorMessage = $"上游节点 {sourceNode.Title} 未登记输出 {outputKey}";
            return string.Empty;
        }

        var sourceType = declared.ValueType;
        if (!FlowPortValueTypesCompatible(expectedType, sourceType))
        {
            errorMessage = $"上游输出 {declared.Key}({FlowPortValueTypeName(sourceType)}) 与输入类型 {FlowPortValueTypeName(expectedType)} 不匹配";
            return string.Empty;
        }

        var resolved = ContextNodeOutput(context, sourceNodeId, declared.SourceKey);
        if (string.IsNullOrEmpty(resolved))
        {
            errorMessage = $"上游节点 {sourceNode.Title} 的输出 {declared.Key} 暂无值";
            return string.Empty;
        }

        if (!ValidateResolvedPortValue(expectedType, resolved, out errorMessage))
            return string.Empty;

        ok = true;
        return NormalizeResolvedPortValue(expectedType, resolved);
    }

    public static string DescribeInputBinding(JsonObject config, string inputKey, FlowNodeType nodeType = FlowNodeType.Delay)
    {
        var working = JsonNode.Parse(config.ToJsonString())!.AsObject();
        MigrateLegacyInputBindings(nodeType, working);
        var binding = InputBindingForKey(working, inputKey);

        if (binding.Count == 0)
        {
            return inputKey switch
            {
                "value" => working["value"]?.ToString() ?? string.Empty,
                "angle" => working["angle"]?.GetValue<double>().ToString() ?? "0",
                "delayMs" => working["delayMs"]?.GetValue<int>().ToString() ?? "500",
                _ => string.Empty,
            };
        }

        var mode = InputBindModeFromString(binding["mode"]?.ToString());
        if (mode == FlowInputBindMode.Fixed)
            return binding["fixedValue"]?.ToString() ?? string.Empty;

        if (mode == FlowInputBindMode.Global)
        {
            var entry = AppSettings.Instance.GlobalVariableById(binding["globalVarId"]?.ToString() ?? string.Empty);
            if (entry == null)
                return "(全局变量已删除)";
            return $"全局:{entry.Name} ({GlobalVariableValidation.TypeDisplayName(entry.DataType)})";
        }

        var outputKey = binding["outputKey"]?.ToString() ?? "value";
        var sourceNodeId = binding["sourceNodeId"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(sourceNodeId))
            return $"上游:.{outputKey}";

        return $"上游:{sourceNodeId}.{outputKey}";
    }

    private static string ContextNodeOutput(IReadOnlyDictionary<string, object?> context, string nodeId, string sourceKey)
    {
        if (context.TryGetValue($"nodeOut_{nodeId}", out var outputsObj) && outputsObj is JsonObject outputs)
        {
            if (outputs[sourceKey] != null)
                return outputs[sourceKey]!.ToString();
        }

        if (sourceKey == "value" && context.TryGetValue($"out_{nodeId}", out var legacy))
            return legacy?.ToString() ?? string.Empty;

        return string.Empty;
    }

    private static bool ValidateResolvedPortValue(
        FlowPortValueType expectedType,
        string value,
        out string? errorMessage)
    {
        errorMessage = null;
        var globalType = GlobalTypeFromPortType(expectedType);
        if (!GlobalVariableValidation.Validate(globalType, value, out errorMessage))
            return false;

        return true;
    }

    private static string NormalizeResolvedPortValue(FlowPortValueType expectedType, string value)
    {
        var globalType = GlobalTypeFromPortType(expectedType);
        return GlobalVariableValidation.Normalize(globalType, value);
    }

    private static GlobalVariableType GlobalTypeFromPortType(FlowPortValueType type) => type switch
    {
        FlowPortValueType.Bool => GlobalVariableType.Bool,
        FlowPortValueType.Int => GlobalVariableType.Int,
        FlowPortValueType.Float => GlobalVariableType.Float,
        _ => GlobalVariableType.String,
    };
}
