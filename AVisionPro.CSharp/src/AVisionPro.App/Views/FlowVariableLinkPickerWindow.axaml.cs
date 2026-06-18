using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AVisionPro.App.FlowEditor;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Flow;

namespace AVisionPro.App.Views;

public partial class FlowVariableLinkPickerWindow : Window
{
    private readonly FlowGraphNode _node;
    private readonly FlowCanvasState _state;
    private readonly FlowPortValueType _expectedType;
    private readonly string _initialSourceNodeId;
    private readonly string _initialOutputKey;
    private readonly string _initialGlobalVarId;
    private readonly FlowInputBindMode _initialMode;

    public FlowVariableLinkPickerWindow(
        FlowGraphNode node,
        FlowCanvasState state,
        FlowPortValueType expectedType,
        FlowInputBindMode initialMode,
        string sourceNodeId,
        string outputKey,
        string globalVarId)
    {
        InitializeComponent();
        _node = node;
        _state = state;
        _expectedType = expectedType;
        _initialMode = initialMode;
        _initialSourceNodeId = sourceNodeId;
        _initialOutputKey = outputKey;
        _initialGlobalVarId = globalVarId;

        HintText.Text = $"请选择类型为 {FlowNodeInputBinding.FlowPortValueTypeName(expectedType)} 的变量。";

        var roots = BuildTreeRoots();
        LinkTree.ItemsSource = roots;
        LinkTree.SelectionChanged += (_, _) => RefreshOkButton();

        var initial = FindInitialSelection(roots);
        if (initial != null)
            LinkTree.SelectedItem = initial;

        RefreshOkButton();

        Dispatcher.UIThread.Post(ExpandTree, DispatcherPriority.Loaded);
    }

    private List<FlowVariableLinkTreeItem> BuildTreeRoots()
    {
        var roots = new List<FlowVariableLinkTreeItem>();
        var globalRoot = BuildGlobalVariablesRoot();
        if (globalRoot.Children.Count > 0)
            roots.Add(globalRoot);

        var moduleRoot = BuildUpstreamModulesRoot();
        if (moduleRoot.Children.Count > 0)
            roots.Add(moduleRoot);

        if (roots.Count == 0)
        {
            roots.Add(new FlowVariableLinkTreeItem
            {
                Title = "（无可用绑定源）",
            });
        }

        return roots;
    }

    private FlowVariableLinkTreeItem BuildGlobalVariablesRoot()
    {
        var root = new FlowVariableLinkTreeItem { Title = "全局变量" };
        var groups = AppSettings.Instance.GlobalVariableGroups;
        var variables = AppSettings.Instance.GlobalVariables;

        foreach (var group in groups)
        {
            var groupNode = new FlowVariableLinkTreeItem { Title = group.Name };
            foreach (var entry in variables.Where(item => item.GroupId == group.Id))
            {
                var entryType = FlowNodeInputBinding.FlowPortValueTypeFromGlobal(entry.DataType);
                if (!FlowNodeInputBinding.FlowPortValueTypesCompatible(_expectedType, entryType))
                    continue;

                groupNode.Children.Add(new FlowVariableLinkTreeItem
                {
                    Title = $"{entry.Name} ({GlobalVariableValidation.TypeDisplayName(entry.DataType)}) = {entry.Value}",
                    IsSelectable = true,
                    BindMode = FlowInputBindMode.Global,
                    GlobalVarId = entry.Id,
                    DisplayText = $"全局:{entry.Name}",
                });
            }

            if (groupNode.Children.Count > 0)
                root.Children.Add(groupNode);
        }

        var ungrouped = variables.Where(item =>
            string.IsNullOrEmpty(item.GroupId)
            || groups.All(group => group.Id != item.GroupId)).ToList();
        if (ungrouped.Count > 0)
        {
            var otherGroup = new FlowVariableLinkTreeItem { Title = "未分组" };
            foreach (var entry in ungrouped)
            {
                var entryType = FlowNodeInputBinding.FlowPortValueTypeFromGlobal(entry.DataType);
                if (!FlowNodeInputBinding.FlowPortValueTypesCompatible(_expectedType, entryType))
                    continue;

                otherGroup.Children.Add(new FlowVariableLinkTreeItem
                {
                    Title = $"{entry.Name} ({GlobalVariableValidation.TypeDisplayName(entry.DataType)}) = {entry.Value}",
                    IsSelectable = true,
                    BindMode = FlowInputBindMode.Global,
                    GlobalVarId = entry.Id,
                    DisplayText = $"全局:{entry.Name}",
                });
            }

            if (otherGroup.Children.Count > 0)
                root.Children.Add(otherGroup);
        }

        return root;
    }

    private FlowVariableLinkTreeItem BuildUpstreamModulesRoot()
    {
        var root = new FlowVariableLinkTreeItem { Title = "上游模块" };
        var addedNodeIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pred in _state.PredecessorNodes(_node.Id))
        {
            if (!addedNodeIds.Add(pred.Id))
                continue;

            var moduleNode = BuildModuleNode(pred, disconnected: false);
            if (moduleNode.Children.Count > 0)
                root.Children.Add(moduleNode);
        }

        if (!string.IsNullOrEmpty(_initialSourceNodeId)
            && !addedNodeIds.Contains(_initialSourceNodeId))
        {
            var saved = _state.FindNode(_initialSourceNodeId);
            if (saved != null)
            {
                var moduleNode = BuildModuleNode(saved, disconnected: true);
                if (moduleNode.Children.Count > 0)
                    root.Children.Add(moduleNode);
            }
        }

        return root;
    }

    private FlowVariableLinkTreeItem BuildModuleNode(FlowGraphNode sourceNode, bool disconnected)
    {
        var sourceConfig = ParseNodeConfig(sourceNode.Config);
        if (!FlowNodeInputBinding.FlowNodeProducesOutput(sourceConfig, sourceNode.NodeType))
            return new FlowVariableLinkTreeItem { Title = sourceNode.Title };

        var typeName = FlowNodeTypeNames.GetName(sourceNode.NodeType);
        var title = disconnected
            ? $"{typeName} · {sourceNode.Title} (已断开)"
            : $"{typeName} · {sourceNode.Title}";

        var moduleNode = new FlowVariableLinkTreeItem { Title = title };

        foreach (var port in FlowNodeOutputCollection.GetDeclaredOutputEntries(sourceConfig, sourceNode.NodeType))
        {
            if (!FlowNodeInputBinding.FlowPortValueTypesCompatible(_expectedType, port.ValueType))
                continue;

            var typeLabel = !string.IsNullOrEmpty(port.PlcDataTypeName)
                ? port.PlcDataTypeName
                : FlowNodeInputBinding.FlowPortValueTypeName(port.ValueType);

            moduleNode.Children.Add(new FlowVariableLinkTreeItem
            {
                Title = $"{port.Label} ({typeLabel})",
                IsSelectable = true,
                BindMode = FlowInputBindMode.Upstream,
                SourceNodeId = sourceNode.Id,
                OutputKey = port.Key,
                DisplayText = $"模块:{sourceNode.Title}.{port.Label}",
            });
        }

        return moduleNode;
    }

    private FlowVariableLinkTreeItem? FindInitialSelection(IEnumerable<FlowVariableLinkTreeItem> roots)
    {
        foreach (var root in roots)
        {
            var found = FindInitialSelectionRecursive(root);
            if (found != null)
                return found;
        }

        return null;
    }

    private FlowVariableLinkTreeItem? FindInitialSelectionRecursive(FlowVariableLinkTreeItem node)
    {
        if (node.IsSelectable)
        {
            if (_initialMode == FlowInputBindMode.Global
                && node.BindMode == FlowInputBindMode.Global
                && node.GlobalVarId == _initialGlobalVarId)
                return node;

            if (_initialMode == FlowInputBindMode.Upstream
                && node.BindMode == FlowInputBindMode.Upstream
                && node.SourceNodeId == _initialSourceNodeId)
            {
                var sourceNode = _state.FindNode(_initialSourceNodeId);
                if (sourceNode != null)
                {
                    var normalized = FlowNodeOutputCollection.NormalizeBindingOutputKey(
                        ParseNodeConfig(sourceNode.Config),
                        sourceNode.NodeType,
                        _initialOutputKey);
                    if (node.OutputKey == normalized)
                        return node;
                }
                else if (node.OutputKey == _initialOutputKey)
                {
                    return node;
                }
            }
        }

        foreach (var child in node.Children)
        {
            var found = FindInitialSelectionRecursive(child);
            if (found != null)
                return found;
        }

        return null;
    }

    private void ExpandTree()
    {
        if (LinkTree.Items == null)
            return;

        foreach (var item in LinkTree.Items)
        {
            if (LinkTree.ContainerFromItem(item) is TreeViewItem container)
                ExpandRecursive(container);
        }
    }

    private static void ExpandRecursive(TreeViewItem item)
    {
        item.IsExpanded = true;
        item.ApplyTemplate();
        if (item.Items == null)
            return;

        foreach (var child in item.Items)
        {
            if (item.ContainerFromItem(child) is TreeViewItem childContainer)
                ExpandRecursive(childContainer);
        }
    }

    private void RefreshOkButton()
    {
        OkButton.IsEnabled = LinkTree.SelectedItem is FlowVariableLinkTreeItem { IsSelectable: true };
    }

    private void OnTreeDoubleTapped(object? sender, RoutedEventArgs e)
    {
        if (LinkTree.SelectedItem is FlowVariableLinkTreeItem { IsSelectable: true })
            OnOkClick(sender, e);
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (LinkTree.SelectedItem is not FlowVariableLinkTreeItem selected || !selected.IsSelectable)
        {
            HintText.Text = "请在树中选择可绑定的末级变量。";
            return;
        }

        if (selected.BindMode == FlowInputBindMode.Global)
        {
            var entry = AppSettings.Instance.GlobalVariableById(selected.GlobalVarId);
            if (entry == null)
            {
                HintText.Text = "全局变量不存在。";
                return;
            }

            var globalType = FlowNodeInputBinding.FlowPortValueTypeFromGlobal(entry.DataType);
            if (!FlowNodeInputBinding.FlowPortValueTypesCompatible(_expectedType, globalType))
            {
                HintText.Text =
                    $"全局变量类型 {FlowNodeInputBinding.FlowPortValueTypeName(globalType)} 与所需类型 {FlowNodeInputBinding.FlowPortValueTypeName(_expectedType)} 不匹配。";
                return;
            }

            Close(new FlowVariableLinkResult
            {
                Mode = FlowInputBindMode.Global,
                GlobalVarId = selected.GlobalVarId,
                DisplayText = selected.DisplayText,
            });
            return;
        }

        if (string.IsNullOrEmpty(selected.SourceNodeId))
        {
            HintText.Text = "请选择上游模块输出。";
            return;
        }

        if (!FlowNodeInputBinding.IsValidPredecessorBinding(_node.Id, selected.SourceNodeId, BuildPredecessorMap()))
        {
            HintText.Text = "所选模块不是当前模块的上游前节点。";
            return;
        }

        var sourceNode = _state.FindNode(selected.SourceNodeId);
        var sourceConfig = sourceNode != null ? ParseNodeConfig(sourceNode.Config) : new JsonObject();
        var declared = sourceNode != null
            ? FlowNodeOutputCollection.FindOutputEntryForBinding(
                sourceConfig,
                sourceNode.NodeType,
                selected.OutputKey)
            : null;
        if (declared == null)
        {
            HintText.Text = "所选输出不存在。";
            return;
        }

        if (!FlowNodeInputBinding.FlowPortValueTypesCompatible(_expectedType, declared.ValueType))
        {
            HintText.Text =
                $"输出类型 {FlowNodeInputBinding.FlowPortValueTypeName(declared.ValueType)} 与所需类型 {FlowNodeInputBinding.FlowPortValueTypeName(_expectedType)} 不匹配。";
            return;
        }

        Close(new FlowVariableLinkResult
        {
            Mode = FlowInputBindMode.Upstream,
            SourceNodeId = selected.SourceNodeId,
            OutputKey = selected.OutputKey,
            DisplayText = selected.DisplayText,
        });
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

    private IReadOnlyDictionary<string, List<string>> BuildPredecessorMap()
    {
        var map = new Dictionary<string, List<string>>();
        foreach (var conn in _state.Graph.Connections)
        {
            if (!map.TryGetValue(conn.To, out var preds))
            {
                preds = [];
                map[conn.To] = preds;
            }

            preds.Add(conn.From);
        }

        return map;
    }

    private static JsonObject ParseNodeConfig(JsonElement config) =>
        config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(config.GetRawText())!.AsObject()
            : new JsonObject();
}
