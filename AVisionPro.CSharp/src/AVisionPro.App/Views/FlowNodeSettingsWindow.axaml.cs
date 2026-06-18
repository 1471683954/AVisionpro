using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.FlowEditor;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Settings;
using AVisionPro.Flow;
using AVisionPro.Scripting;

namespace AVisionPro.App.Views;

public sealed class FlowNodeSettingsResult
{
    public required string Title { get; init; }
    public required JsonObject Config { get; init; }
}

public partial class FlowNodeSettingsWindow : Window
{
    private readonly FlowGraphNode _node;
    private readonly FlowCanvasState _state;
    private readonly string _flowId;
    private readonly bool _readOnly;
    private readonly Func<bool> _canRun;
    private readonly Action<JsonObject> _onRun;
    private JsonObject _workingConfig = new();
    private readonly RunConfigControls _runControls = new();
    private readonly FlowNodeBindableFieldsBuilder _bindableFields = new();
    private EventHandler<FlowNodeFinishedManagerEventArgs>? _pendingRunHandler;

    public FlowNodeSettingsWindow(
        FlowGraphNode node,
        FlowCanvasState state,
        string flowId,
        bool readOnly,
        Func<bool> canRun,
        Action<JsonObject> onRun)
    {
        InitializeComponent();
        _node = node;
        _state = state;
        _flowId = flowId;
        _readOnly = readOnly;
        _canRun = canRun;
        _onRun = onRun;

        Title = $"{FlowNodeTypeNames.GetName(node.NodeType)} - 节点设置";
        RunButton.IsEnabled = !readOnly;

        _workingConfig = MergeWithDefaults(node.NodeType, ParseConfig(node.Config));
        var isBranch = node.NodeType == FlowNodeType.Branch;
        var isReadPlc = node.NodeType == FlowNodeType.ReadPlc;
        var isScript = node.NodeType == FlowNodeType.CSharpScript;
        BranchConditionsPanel.IsVisible = isBranch;
        ReadPlcVariablesPanel.IsVisible = isReadPlc;
        CSharpScriptPanel.IsVisible = isScript;
        if (isBranch)
        {
            Width = Math.Max(Width, 820);
            MinWidth = 760;
            RunPanel.IsVisible = false;
            BranchConditionsPanel.Initialize(node, state, readOnly);
            BranchConditionsPanel.LoadFromConfig(_workingConfig);
        }
        else if (isReadPlc)
        {
            Width = Math.Max(Width, 860);
            MinWidth = 800;
            RunPanel.IsVisible = false;
            ReadPlcVariablesPanel.Initialize(readOnly);
            ReadPlcVariablesPanel.LoadFromConfig(_workingConfig);
        }
        else if (isScript)
        {
            SettingsScrollViewer.IsVisible = false;
            CSharpScriptPanel.IsVisible = true;
            Title = $"C# 脚本 · {_node.Title}";
            Width = Math.Max(Width, 1040);
            MinWidth = 900;
            Height = Math.Max(Height, 760);
            MinHeight = 600;
            RunPanel.IsVisible = false;
            CSharpScriptPanel.Initialize(this, node, state, flowId, readOnly);
            CSharpScriptPanel.RunRequested += () => OnRunClick(null, new RoutedEventArgs());
            CSharpScriptPanel.LoadFromConfig(_workingConfig);
        }
        else
        {
            SettingsScrollViewer.IsVisible = true;
            CSharpScriptPanel.IsVisible = false;
            RunPanel.IsVisible = true;
            RunButton.IsVisible = true;
            BuildRunPanel(node.NodeType, _workingConfig);
        }

        RefreshRunButtonState();
    }

    private void RefreshRunButtonState() => RunButton.IsEnabled = ! _readOnly && _canRun();

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (!TryBuildConfig(out var config, out var error))
        {
            ShowError(error);
            return;
        }

        Close(new FlowNodeSettingsResult
        {
            Title = _node.Title,
            Config = config,
        });
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        DetachRunHandler();
        Close(null);
    }

    protected override void OnClosed(EventArgs e)
    {
        DetachRunHandler();
        base.OnClosed(e);
    }

    private void OnRunClick(object? sender, RoutedEventArgs e)
    {
        if (_readOnly)
            return;

        if (!_canRun())
        {
            ShowError("流程正在运行，无法执行单节点调试");
            return;
        }

        if (!TryBuildConfig(out var config, out var error))
        {
            ShowError(error);
            return;
        }

        if (_node.NodeType == FlowNodeType.CSharpScript)
        {
            if (!CSharpScriptPanel.TryCompile(out error))
            {
                ShowError(error ?? "编译失败，无法运行");
                return;
            }

            config = JsonNode.Parse(_workingConfig.ToJsonString())!.AsObject();
            CSharpScriptPanel.SaveToConfig(config);
            FlowScriptConfig.SyncDeclaredOutputs(config);
        }

        ClearError();
        _onRun(config);
        AttachRunCompletionHandler();
        RefreshRunButtonState();
    }

    private void AttachRunCompletionHandler()
    {
        DetachRunHandler();
        _pendingRunHandler = (_, e) =>
        {
            if (e.FlowId != _flowId || e.NodeId != _node.Id)
                return;

            Avalonia.Threading.Dispatcher.UIThread.Post(RefreshRunButtonState);
            DetachRunHandler();
        };
        FlowRunnerManager.Instance.NodeFinished += _pendingRunHandler;
    }

    private void DetachRunHandler()
    {
        if (_pendingRunHandler == null)
            return;

        FlowRunnerManager.Instance.NodeFinished -= _pendingRunHandler;
        _pendingRunHandler = null;
    }

    private bool TryBuildConfig(out JsonObject config, out string error)
    {
        config = JsonNode.Parse(_workingConfig.ToJsonString())!.AsObject();
        if (_node.NodeType == FlowNodeType.Branch)
        {
            BranchConditionsPanel.SaveToConfig(config);
            if (!BranchConditionsPanel.Validate(out error))
                return false;
            if (!BranchConditionsPanel.ApplyBranchConnections(out error))
                return false;
        }
        else if (_node.NodeType == FlowNodeType.ReadPlc)
        {
            ReadPlcVariablesPanel.SaveToConfig(config);
            if (!ReadPlcVariablesPanel.Validate(out error))
                return false;
        }
        else if (_node.NodeType == FlowNodeType.CSharpScript)
        {
            CSharpScriptPanel.SaveToConfig(config);
            if (!CSharpScriptPanel.Validate(out error))
                return false;
            FlowScriptConfig.SyncDeclaredOutputs(config);
        }
        else
        {
            ApplyRunConfig(config);
            FlowNodeOutputCollection.EnsureDefaultOutputs(config, _node.NodeType);
            FlowNodeOutputCollection.SyncOutputTypesFromTemplate(config, _node.NodeType);
        }

        if (!_bindableFields.Validate(out var bindingError))
        {
            error = bindingError ?? "输入绑定无效";
            return false;
        }

        if (_node.NodeType != FlowNodeType.CSharpScript
            && !ValidateRunConfig(config, out error))
            return false;

        error = string.Empty;
        return true;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }

    private void ClearError()
    {
        ErrorText.Text = string.Empty;
        ErrorText.IsVisible = false;
    }

    private static JsonObject ParseConfig(JsonElement config) =>
        config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(config.GetRawText())!.AsObject()
            : new JsonObject();

    private static JsonObject MergeWithDefaults(FlowNodeType type, JsonObject existing)
    {
        var defaults = JsonNode.Parse(FlowNodeConfigDefaults.CreateDefaultConfig(type).GetRawText())!.AsObject();
        foreach (var property in existing)
            defaults[property.Key] = property.Value?.DeepClone();
        return defaults;
    }

    private void BuildRunPanel(FlowNodeType type, JsonObject config)
    {
        RunPanel.Children.Clear();
        _runControls.Reset();
        _bindableFields.Clear();

        RunPanel.Children.Add(new TextBlock
        {
            Text = "配置模块运行参数，点击「运行」可单独调试此模块。",
            Foreground = Avalonia.Media.Brush.Parse("#8a9aaa"),
            FontSize = 12,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });

        switch (type)
        {
            case FlowNodeType.WritePlc:
                _runControls.PlcVariableCombo = AddPlcVariableRow("PLC 变量:", config["variableId"]?.ToString());
                break;
            case FlowNodeType.ReadVisionVar:
                _runControls.VisionServerCombo = AddVisionServerRow("视觉服务器:", config["serverId"]?.ToString());
                _runControls.VarNameBox = AddTextRow("变量名:", config["varName"]?.ToString());
                break;
            case FlowNodeType.WriteVisionVar:
                _runControls.VisionServerCombo = AddVisionServerRow("视觉服务器:", config["serverId"]?.ToString());
                _runControls.VarNameBox = AddTextRow("变量名:", config["varName"]?.ToString());
                _runControls.ValueTypeCombo = AddValueTypeRow(config["valueType"]?.ToString());
                break;
            case FlowNodeType.VisionProcess:
                _runControls.VisionServerCombo = AddVisionServerRow("视觉服务器:", config["serverId"]?.ToString());
                break;
            case FlowNodeType.ReadImage:
                _runControls.VarNameBox = AddTextRow("图像变量名:", config["varName"]?.ToString() ?? "image");
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                _runControls.SerialPortCombo = AddSerialPortRow("串口:", config["serialPortId"]?.ToString());
                _runControls.SpeedBox = AddNumericRow("速度:", config["speed"]?.GetValue<double>() ?? 100.0);
                break;
            case FlowNodeType.DisplayView:
                _runControls.SourceNodeCombo = AddMatSourceNodeRow("图像源节点:", config["sourceNodeId"]?.ToString());
                _runControls.BoolSourceNodeCombo = AddOutputSourceNodeRow("OK/NG 源节点:", config["boolSourceNodeId"]?.ToString(), optional: true);
                _runControls.WindowIndexBox = AddIntRow("窗口序号:", config["windowIndex"]?.GetValue<int>() ?? 0);
                break;
            case FlowNodeType.SaveImage:
                _runControls.SourceNodeCombo = AddMatSourceNodeRow("图像源节点:", config["sourceNodeId"]?.ToString());
                _runControls.SaveFolderBox = AddTextRow("保存目录:", config["saveFolder"]?.ToString());
                break;
            case FlowNodeType.Delay:
                break;
            case FlowNodeType.Branch:
                break;
            default:
                RunPanel.Children.Add(new TextBlock
                {
                    Text = "此模块暂无额外运行参数。",
                    Foreground = Avalonia.Media.Brush.Parse("#b0bec8"),
                });
                break;
        }

        _bindableFields.Build(RunPanel, this, _node, _state, _readOnly, config);
    }

    private ComboBox AddPlcVariableRow(string label, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择 PLC 变量）", string.Empty) };
        foreach (var entry in AppSettings.Instance.PlcVariables)
            items.Add(($"{entry.Name} (DB{entry.DbNumber}.{entry.Offset})", entry.Id));

        var combo = CreateLabeledCombo(label, items, selectedId ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private ComboBox AddVisionServerRow(string label, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择视觉服务器）", string.Empty) };
        foreach (var entry in AppSettings.Instance.VisionServers)
            items.Add(($"{entry.Name} ({entry.Host}:{entry.Port})", entry.Id));

        var combo = CreateLabeledCombo(label, items, selectedId ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private ComboBox AddSerialPortRow(string label, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择串口）", string.Empty) };
        foreach (var entry in AppSettings.Instance.SerialPorts)
            items.Add(($"{entry.Name} ({entry.PortName})", entry.Id));

        var combo = CreateLabeledCombo(label, items, selectedId ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private ComboBox AddMatSourceNodeRow(string label, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择 mat 来源）", string.Empty) };
        var added = new HashSet<string>();
        foreach (var node in _state.PredecessorNodes(_node.Id))
        {
            if (node.NodeType != FlowNodeType.ReadVisionVar)
                continue;
            if (!FlowNodeConfigDefaults.IsMatReadVisionVarConfig(node.Config))
                continue;

            added.Add(node.Id);
            var varName = ReadConfigString(node.Config, "varName");
            var display = string.IsNullOrEmpty(varName)
                ? $"{FlowNodeTypeNames.GetName(node.NodeType)} · {node.Title}"
                : $"{FlowNodeTypeNames.GetName(node.NodeType)} · {node.Title}（{varName}）";
            items.Add((display, node.Id));
        }

        AppendDisconnectedNode(items, added, selectedId);
        var combo = CreateLabeledCombo(label, items, selectedId ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private ComboBox AddOutputSourceNodeRow(string label, string? selectedId, bool optional = false)
    {
        var items = new List<(string Label, string Value)>
        {
            (optional ? "（无）" : "（请选择上游节点）", string.Empty),
        };
        var added = new HashSet<string>();
        foreach (var node in _state.PredecessorNodes(_node.Id))
        {
            var nodeConfig = ParseConfig(node.Config);
            if (!FlowNodeInputBinding.FlowNodeProducesOutput(nodeConfig, node.NodeType))
                continue;

            added.Add(node.Id);
            items.Add(($"{FlowNodeTypeNames.GetName(node.NodeType)} · {node.Title}", node.Id));
        }

        AppendDisconnectedNode(items, added, selectedId);
        var combo = CreateLabeledCombo(label, items, selectedId ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private void AppendDisconnectedNode(List<(string Label, string Value)> items, HashSet<string> added, string? selectedId)
    {
        if (string.IsNullOrEmpty(selectedId) || added.Contains(selectedId))
            return;

        var saved = _state.FindNode(selectedId);
        if (saved == null)
            return;

        items.Add((
            $"{FlowNodeTypeNames.GetName(saved.NodeType)} · {saved.Title} (已断开)",
            saved.Id));
    }

    private static string ReadConfigString(JsonElement config, string key)
    {
        if (config.ValueKind != JsonValueKind.Object)
            return string.Empty;
        return config.TryGetProperty(key, out var value) ? value.ToString() : string.Empty;
    }

    private static readonly (string Label, string Value)[] ValueTypeItems =
    [
        ("自动", string.Empty),
        ("Bool", "bool"),
        ("Int", "int"),
        ("Float", "float"),
        ("String", "string"),
    ];

    private ComboBox AddValueTypeRow(string? selected)
    {
        var combo = CreateLabeledCombo("值类型:", ValueTypeItems, selected ?? string.Empty);
        combo.IsEnabled = !_readOnly;
        return combo;
    }

    private TextBox AddTextRow(string label, string? value)
    {
        var box = new TextBox { Text = value ?? string.Empty, IsReadOnly = _readOnly };
        RunPanel.Children.Add(CreateFieldRow(label, box));
        return box;
    }

    private NumericUpDown AddNumericRow(string label, double value)
    {
        var box = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 99999,
            Increment = 1,
            FormatString = "0.###",
            Value = (decimal)value,
            IsEnabled = !_readOnly,
        };
        RunPanel.Children.Add(CreateFieldRow(label, box));
        return box;
    }

    private NumericUpDown AddIntRow(string label, int value)
    {
        var box = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 32,
            Value = value,
            IsEnabled = !_readOnly,
        };
        RunPanel.Children.Add(CreateFieldRow(label, box));
        return box;
    }

    private ComboBox CreateLabeledCombo(string label, IReadOnlyList<(string Label, string Value)> items, string selectedValue)
    {
        var combo = new ComboBox();
        SetComboItems(combo, items, selectedValue);
        RunPanel.Children.Add(CreateFieldRow(label, combo));
        return combo;
    }

    private void ApplyRunConfig(JsonObject config)
    {
        if (_runControls.PlcVariableCombo != null)
            config["variableId"] = GetComboValue(_runControls.PlcVariableCombo);
        if (_runControls.VisionServerCombo != null)
            config["serverId"] = GetComboValue(_runControls.VisionServerCombo);
        if (_runControls.VarNameBox != null)
            config["varName"] = _runControls.VarNameBox.Text?.Trim() ?? string.Empty;
        if (_runControls.ValueTypeCombo != null)
            config["valueType"] = GetComboValue(_runControls.ValueTypeCombo);
        if (_runControls.SerialPortCombo != null)
            config["serialPortId"] = GetComboValue(_runControls.SerialPortCombo);
        if (_runControls.SpeedBox?.Value != null)
            config["speed"] = (double)_runControls.SpeedBox.Value;
        if (_runControls.SourceNodeCombo != null)
            config["sourceNodeId"] = GetComboValue(_runControls.SourceNodeCombo);
        if (_runControls.BoolSourceNodeCombo != null)
            config["boolSourceNodeId"] = GetComboValue(_runControls.BoolSourceNodeCombo);
        if (_runControls.WindowIndexBox?.Value != null)
            config["windowIndex"] = (int)_runControls.WindowIndexBox.Value;
        if (_runControls.SaveFolderBox != null)
            config["saveFolder"] = _runControls.SaveFolderBox.Text?.Trim() ?? string.Empty;

        _bindableFields.ApplyTo(config);
    }

    private bool ValidateRunConfig(JsonObject config, out string error)
    {
        error = string.Empty;
        switch (_node.NodeType)
        {
            case FlowNodeType.WritePlc:
                if (string.IsNullOrEmpty(config["variableId"]?.ToString()))
                {
                    error = "请选择 PLC 变量";
                    return false;
                }
                break;
            case FlowNodeType.ReadVisionVar:
            case FlowNodeType.WriteVisionVar:
            case FlowNodeType.VisionProcess:
                if (string.IsNullOrEmpty(config["serverId"]?.ToString()))
                {
                    error = "请选择视觉服务器";
                    return false;
                }
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                if (string.IsNullOrEmpty(config["serialPortId"]?.ToString()))
                {
                    error = "请选择串口";
                    return false;
                }
                break;
            case FlowNodeType.DisplayView:
            case FlowNodeType.SaveImage:
                if (!ValidatePredecessorSource(config["sourceNodeId"]?.ToString(), out error))
                    return false;
                if (_node.NodeType == FlowNodeType.DisplayView
                    && !ValidateOptionalPredecessorSource(config["boolSourceNodeId"]?.ToString(), out error))
                    return false;
                break;
            case FlowNodeType.Branch:
                break;
        }

        return true;
    }

    private bool ValidatePredecessorSource(string? sourceNodeId, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            error = "请选择上游前节点";
            return false;
        }

        if (!IsPredecessorNode(sourceNodeId))
        {
            error = "绑定节点不是当前模块的上游前节点";
            return false;
        }

        return true;
    }

    private bool ValidateOptionalPredecessorSource(string? sourceNodeId, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrEmpty(sourceNodeId))
            return true;

        if (!IsPredecessorNode(sourceNodeId))
        {
            error = "绑定节点不是当前模块的上游前节点";
            return false;
        }

        return true;
    }

    private bool IsPredecessorNode(string sourceNodeId) =>
        _state.PredecessorNodes(_node.Id).Any(node => node.Id == sourceNodeId);

    private static Grid CreateFieldRow(string label, Control control)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("110,*"),
        };
        grid.Children.Add(new TextBlock
        {
            Text = label,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Foreground = Avalonia.Media.Brush.Parse("#b8c9d9"),
        });
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
        return grid;
    }

    private static void SetComboItems(ComboBox combo, IReadOnlyList<(string Label, string Value)> items, string selectedValue)
    {
        combo.Tag = items;
        combo.ItemsSource = items.Select(item => item.Label).ToArray();
        var index = items.ToList().FindIndex(item => item.Value == selectedValue);
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    private static string GetComboValue(ComboBox combo)
    {
        if (combo.Tag is not IReadOnlyList<(string Label, string Value)> items)
            return string.Empty;
        if (combo.SelectedIndex >= 0 && combo.SelectedIndex < items.Count)
            return items[combo.SelectedIndex].Value;
        return string.Empty;
    }

    private sealed class RunConfigControls
    {
        public ComboBox? PlcVariableCombo { get; set; }
        public ComboBox? VisionServerCombo { get; set; }
        public TextBox? VarNameBox { get; set; }
        public ComboBox? ValueTypeCombo { get; set; }
        public ComboBox? SerialPortCombo { get; set; }
        public NumericUpDown? SpeedBox { get; set; }
        public ComboBox? SourceNodeCombo { get; set; }
        public ComboBox? BoolSourceNodeCombo { get; set; }
        public NumericUpDown? WindowIndexBox { get; set; }
        public TextBox? SaveFolderBox { get; set; }

        public void Reset()
        {
            PlcVariableCombo = null;
            VisionServerCombo = null;
            VarNameBox = null;
            ValueTypeCombo = null;
            SerialPortCombo = null;
            SpeedBox = null;
            SourceNodeCombo = null;
            BoolSourceNodeCombo = null;
            WindowIndexBox = null;
            SaveFolderBox = null;
        }
    }
}
