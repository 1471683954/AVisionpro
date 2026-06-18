using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.App.Themes;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

/// <summary>可绑定输入控件：固定值输入 + 「绑定」按钮，绑定弹窗统一走 <see cref="FlowVariableLinkPicker"/>。</summary>
public partial class FlowBindableInputControl : UserControl
{
    private FlowGraphNode? _hostNode;
    private FlowCanvasState? _state;
    private Window? _owner;
    private FlowInputPortDef? _port;
    private bool _readOnly;
    private bool _isLinked;
    private JsonObject? _binding;

    private Panel? _valueHost;
    private Control? _fixedInput;
    private TextBox? _linkDisplay;
    private Button? _bindButton;
    private Button? _fixedButton;

    public FlowBindableInputControl()
    {
        InitializeComponent();
    }

    public bool IsLinked => _isLinked;

    public JsonObject? CurrentBinding => _isLinked && _binding != null
        ? JsonNode.Parse(_binding.ToJsonString())!.AsObject()
        : null;

    public event EventHandler? ValueChanged;

    public void Load(
        Window owner,
        FlowGraphNode hostNode,
        FlowCanvasState state,
        bool readOnly,
        FlowInputPortDef port,
        JsonObject config,
        bool compact = false)
    {
        _owner = owner;
        _hostNode = hostNode;
        _state = state;
        _readOnly = readOnly;
        _port = port;

        RootGrid.Children.Clear();
        _valueHost = new Panel();
        _fixedInput = CreateFixedInput(port, config, compact);
        _linkDisplay = new TextBox
        {
            IsReadOnly = true,
            IsVisible = false,
            Foreground = Brush.Parse("#9ec8e8"),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (compact)
            ApplyCompactFieldStyle(_linkDisplay);
        _valueHost.Children.Add(_fixedInput);
        _valueHost.Children.Add(_linkDisplay);
        Grid.SetColumn(_valueHost, 0);
        RootGrid.Children.Add(_valueHost);

        _bindButton = AppControls.CreatePrimaryButton("绑定", !readOnly);
        _bindButton.MinWidth = compact ? 44 : 56;
        _bindButton.Margin = new Thickness(compact ? 4 : 6, 0, 0, 0);
        if (compact)
            ApplyCompactButtonStyle(_bindButton);
        _bindButton.Click += async (_, _) => await OnBindClickAsync();
        Grid.SetColumn(_bindButton, 1);
        RootGrid.Children.Add(_bindButton);

        _fixedButton = AppControls.CreateToolButton("固定值", !readOnly);
        _fixedButton.MinWidth = compact ? 44 : 56;
        _fixedButton.Margin = new Thickness(compact ? 2 : 4, 0, 0, 0);
        _fixedButton.IsVisible = false;
        if (compact)
            ApplyCompactButtonStyle(_fixedButton);
        _fixedButton.Click += (_, _) => SetFixedMode();
        Grid.SetColumn(_fixedButton, 2);
        RootGrid.Children.Add(_fixedButton);

        var binding = FlowNodeInputBinding.InputBindingForKey(config, port.Key);
        _isLinked = FlowVariableLinkPicker.IsLinkedBinding(binding);
        _binding = _isLinked ? JsonNode.Parse(binding.ToJsonString())!.AsObject() : null;
        if (_isLinked && _binding != null && _hostNode != null)
            _linkDisplay.Text = FlowVariableLinkPicker.DescribeBinding(_binding, _hostNode, port.Key);

        UpdateDisplay();
    }

    public void ApplyTo(JsonObject config, string inputKey)
    {
        if (_port == null)
            return;

        JsonObject binding;
        if (_isLinked && _binding != null)
            binding = JsonNode.Parse(_binding.ToJsonString())!.AsObject();
        else
            binding = FlowNodeInputBinding.MakeFixedInputBinding(ReadFixedValue());

        FlowNodeInputBinding.SetInputBinding(config, inputKey, binding);
    }

    public bool Validate(out string? error)
    {
        error = null;
        if (_port == null)
            return true;

        if (_isLinked)
        {
            if (_binding == null || _binding.Count == 0)
            {
                error = "请选择链接变量";
                return false;
            }

            var mode = FlowNodeInputBinding.InputBindModeFromString(_binding["mode"]?.ToString());
            if (mode == FlowInputBindMode.Upstream)
            {
                var sourceNodeId = _binding["sourceNodeId"]?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(sourceNodeId))
                {
                    error = "请选择上游模块";
                    return false;
                }

                if (_hostNode != null && _state != null
                    && !FlowNodeInputBinding.IsValidPredecessorBinding(
                        _hostNode.Id, sourceNodeId, BuildPredecessorMap()))
                {
                    error = "绑定模块不是上游前节点";
                    return false;
                }
            }
            else if (string.IsNullOrEmpty(_binding["globalVarId"]?.ToString()))
            {
                error = "请选择全局变量";
                return false;
            }

            if (_hostNode != null && _state != null
                && !FlowNodeInputBinding.ValidateBindingTypes(
                    _port.ValueType,
                    _binding,
                    _state.FindNode,
                    out var typeError))
            {
                error = typeError ?? "绑定类型不匹配";
                return false;
            }

            return true;
        }

        var globalType = GlobalTypeFromPortType(_port.ValueType);
        var value = ReadFixedValue();
        if (!GlobalVariableValidation.Validate(globalType, value, out error))
            return false;

        return true;
    }

    private async Task OnBindClickAsync()
    {
        if (_readOnly || _port == null || _hostNode == null || _state == null || _owner == null)
            return;

        var result = await FlowVariableLinkPicker.ShowAsync(
            _owner,
            _hostNode,
            _state,
            _port.ValueType,
            _binding);

        if (result == null)
            return;

        _isLinked = true;
        _binding = FlowVariableLinkPicker.ToBindingJson(result);
        if (_linkDisplay != null)
            _linkDisplay.Text = result.DisplayText;

        UpdateDisplay();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetFixedMode()
    {
        _isLinked = false;
        _binding = null;
        UpdateDisplay();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDisplay()
    {
        if (_fixedInput == null || _linkDisplay == null || _fixedButton == null)
            return;

        _fixedInput.IsVisible = !_isLinked;
        _linkDisplay.IsVisible = _isLinked;
        _fixedButton.IsVisible = _isLinked;
    }

    private Control CreateFixedInput(FlowInputPortDef port, JsonObject config, bool compact)
    {
        var binding = FlowNodeInputBinding.InputBindingForKey(config, port.Key);
        var fixedValue = binding.Count == 0
            ? LegacyFixedValue(config, port.Key)
            : binding["fixedValue"]?.ToString() ?? string.Empty;

        if (port.ValueType == FlowPortValueType.Bool)
        {
            var check = new CheckBox { IsEnabled = !_readOnly };
            check.IsChecked = fixedValue.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "on";
            check.IsCheckedChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
            return check;
        }

        if (port.ValueType == FlowPortValueType.Int)
        {
            var numeric = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 600000,
                IsEnabled = !_readOnly,
                Value = int.TryParse(fixedValue, out var v) ? v : 500,
            };
            if (compact)
                ApplyCompactFieldStyle(numeric);
            numeric.ValueChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
            return numeric;
        }

        if (port.ValueType == FlowPortValueType.Float)
        {
            var numeric = new NumericUpDown
            {
                Minimum = -99999,
                Maximum = 99999,
                Increment = 0.1m,
                FormatString = "0.###",
                IsEnabled = !_readOnly,
                Value = double.TryParse(fixedValue, out var v) ? (decimal)v : 0,
            };
            if (compact)
                ApplyCompactFieldStyle(numeric);
            numeric.ValueChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
            return numeric;
        }

        var text = new TextBox
        {
            Text = fixedValue,
            IsEnabled = !_readOnly,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (compact)
            ApplyCompactFieldStyle(text);
        text.LostFocus += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
        return text;
    }

    private string ReadFixedValue()
    {
        if (_fixedInput is CheckBox check)
            return check.IsChecked == true ? "true" : "false";
        if (_fixedInput is NumericUpDown numeric && numeric.Value != null && _port != null)
        {
            if (_port.ValueType == FlowPortValueType.Int)
                return ((int)numeric.Value).ToString();
            return ((double)numeric.Value).ToString("G");
        }

        if (_fixedInput is TextBox text)
            return text.Text?.Trim() ?? string.Empty;

        return string.Empty;
    }

    private static string LegacyFixedValue(JsonObject config, string key) => key switch
    {
        "value" => config["value"]?.ToString() ?? string.Empty,
        "angle" => config["angle"]?.GetValue<double>().ToString("G") ?? "0",
        "delayMs" => config["delayMs"]?.GetValue<int>().ToString() ?? "500",
        _ => string.Empty,
    };

    private IReadOnlyDictionary<string, List<string>> BuildPredecessorMap()
    {
        var map = new Dictionary<string, List<string>>();
        if (_state == null)
            return map;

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

    private static GlobalVariableType GlobalTypeFromPortType(FlowPortValueType type) => type switch
    {
        FlowPortValueType.Bool => GlobalVariableType.Bool,
        FlowPortValueType.Int => GlobalVariableType.Int,
        FlowPortValueType.Float => GlobalVariableType.Float,
        _ => GlobalVariableType.String,
    };

    private static void ApplyCompactFieldStyle(TextBox box)
    {
        box.FontSize = ScriptEditorTheme.PanelFontSize;
        box.MinHeight = ScriptEditorTheme.PanelRowMinHeight;
        box.Padding = new Thickness(6, 4);
    }

    private static void ApplyCompactFieldStyle(NumericUpDown numeric)
    {
        numeric.FontSize = ScriptEditorTheme.PanelFontSize;
        numeric.MinHeight = ScriptEditorTheme.PanelRowMinHeight;
        numeric.Padding = new Thickness(6, 4);
    }

    private static void ApplyCompactButtonStyle(Button button)
    {
        button.FontSize = ScriptEditorTheme.PanelFontSize;
        button.MinHeight = ScriptEditorTheme.PanelRowMinHeight;
        button.Padding = new Thickness(6, 4);
    }
}
