using System.Text.Json.Nodes;
using Avalonia.Controls;
using AVisionPro.App.Views;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

/// <summary>变量链接选择结果（模块输出或全局变量）。</summary>
public sealed class FlowVariableLinkResult
{
    public FlowInputBindMode Mode { get; init; }
    public string SourceNodeId { get; init; } = string.Empty;
    public string OutputKey { get; init; } = string.Empty;
    public string GlobalVarId { get; init; } = string.Empty;
    public string DisplayText { get; init; } = string.Empty;
}

/// <summary>统一的变量链接选择入口，所有界面通过此类打开绑定弹窗。</summary>
public static class FlowVariableLinkPicker
{
    public static async Task<FlowVariableLinkResult?> ShowAsync(
        Window owner,
        FlowGraphNode hostNode,
        FlowCanvasState state,
        FlowPortValueType valueType,
        JsonObject? currentBinding = null)
    {
        currentBinding ??= new JsonObject();
        var mode = FlowNodeInputBinding.InputBindModeFromString(currentBinding["mode"]?.ToString());
        if (mode == FlowInputBindMode.Fixed)
            mode = FlowInputBindMode.Upstream;

        var dialog = new FlowVariableLinkPickerWindow(
            hostNode,
            state,
            valueType,
            mode,
            currentBinding["sourceNodeId"]?.ToString() ?? string.Empty,
            currentBinding["outputKey"]?.ToString() ?? "value",
            currentBinding["globalVarId"]?.ToString() ?? string.Empty);

        return await dialog.ShowDialog<FlowVariableLinkResult?>(owner);
    }

    public static JsonObject ToBindingJson(FlowVariableLinkResult result) => result.Mode switch
    {
        FlowInputBindMode.Global => FlowNodeInputBinding.MakeGlobalInputBinding(result.GlobalVarId),
        FlowInputBindMode.Upstream => FlowNodeInputBinding.MakeUpstreamInputBinding(
            result.SourceNodeId,
            result.OutputKey),
        _ => new JsonObject(),
    };

    public static bool IsLinkedBinding(JsonObject? binding)
    {
        if (binding == null || binding.Count == 0)
            return false;

        var mode = FlowNodeInputBinding.InputBindModeFromString(binding["mode"]?.ToString());
        return mode is FlowInputBindMode.Upstream or FlowInputBindMode.Global;
    }

    public static string DescribeBinding(
        JsonObject binding,
        FlowGraphNode hostNode,
        string inputKey)
    {
        var wrapper = new JsonObject();
        FlowNodeInputBinding.SetInputBinding(wrapper, inputKey, binding);
        return FlowNodeInputBinding.DescribeInputBinding(wrapper, inputKey, hostNode.NodeType);
    }
}
