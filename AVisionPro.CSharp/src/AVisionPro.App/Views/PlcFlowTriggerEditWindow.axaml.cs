using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;

namespace AVisionPro.App.Views;

public partial class PlcFlowTriggerEditWindow : Window
{
    private readonly PlcFlowTriggerEntry _source;
    private readonly IReadOnlyList<PlcVariableEntry> _variables;
    private readonly IReadOnlyList<FlowMeta> _flows;

    public PlcFlowTriggerEditWindow(
        PlcFlowTriggerEntry entry,
        IReadOnlyList<PlcVariableEntry> variables,
        IReadOnlyList<FlowMeta> flows)
    {
        InitializeComponent();
        _source = entry;
        _variables = variables;
        _flows = flows;
        Title = string.IsNullOrEmpty(entry.Id) ? "添加触发规则" : "编辑触发规则";
        TitleText.Text = Title;

        VariableBox.ItemsSource = _variables.Select(v => v.Name).ToArray();
        VariableBox.Tag = _variables;
        FlowBox.ItemsSource = _flows.Select(f => f.Name).ToArray();
        FlowBox.Tag = _flows;

        var varIndex = _variables.ToList().FindIndex(v => v.Id == entry.VariableId);
        VariableBox.SelectedIndex = varIndex >= 0 ? varIndex : (_variables.Count > 0 ? 0 : -1);
        var flowIndex = _flows.ToList().FindIndex(f => f.Id == entry.FlowId);
        FlowBox.SelectedIndex = flowIndex >= 0 ? flowIndex : (_flows.Count > 0 ? 0 : -1);

        FromBox.Text = entry.FromValue;
        ToBox.Text = entry.ToValue;
        EnabledBox.IsChecked = entry.Enabled;
    }

    public PlcFlowTriggerEntry? Result { get; private set; }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (VariableBox.SelectedIndex < 0)
        {
            TitleText.Text = "请选择 PLC 变量";
            return;
        }

        if (string.IsNullOrWhiteSpace(FromBox.Text) || string.IsNullOrWhiteSpace(ToBox.Text))
        {
            TitleText.Text = "请填写触发前后的值";
            return;
        }

        if (FromBox.Text.Trim() == ToBox.Text.Trim())
        {
            TitleText.Text = "「从」和「到」不能相同";
            return;
        }

        if (FlowBox.SelectedIndex < 0)
        {
            TitleText.Text = "请选择要触发的流程";
            return;
        }

        var variable = _variables[VariableBox.SelectedIndex];
        var flow = _flows[FlowBox.SelectedIndex];
        Result = new PlcFlowTriggerEntry
        {
            Id = string.IsNullOrEmpty(_source.Id) ? Guid.NewGuid().ToString("N") : _source.Id,
            VariableId = variable.Id,
            FromValue = FromBox.Text.Trim(),
            ToValue = ToBox.Text.Trim(),
            FlowId = flow.Id,
            Enabled = EnabledBox.IsChecked == true,
        };
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
