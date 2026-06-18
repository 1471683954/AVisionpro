using System.Collections.ObjectModel;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AVisionPro.App.ViewModels;

public partial class PlcFlowTriggerRowViewModel : ViewModelBase
{
    public PlcFlowTriggerRowViewModel(
        PlcFlowTriggerEntry entry,
        IReadOnlyList<PlcVariableEntry> variables,
        IReadOnlyList<FlowMeta> flows)
    {
        Entry = entry;
        VariableName = variables.FirstOrDefault(v => v.Id == entry.VariableId)?.Name ?? entry.VariableId;
        FlowName = flows.FirstOrDefault(f => f.Id == entry.FlowId)?.Name ?? entry.FlowId;
    }

    public PlcFlowTriggerEntry Entry { get; }

    public string VariableName { get; }
    public string ConditionText => Entry.ConditionText;
    public string FlowName { get; }
    public string EnabledText => Entry.Enabled ? "是" : "否";
}

public sealed partial class PlcFlowTriggerDialogViewModel : ViewModelBase
{
    private readonly List<PlcFlowTriggerEntry> _triggers;
    private readonly IReadOnlyList<PlcVariableEntry> _variables;
    private readonly IReadOnlyList<FlowMeta> _flows;

    public PlcFlowTriggerDialogViewModel(
        IReadOnlyList<PlcVariableEntry> variables,
        IReadOnlyList<PlcFlowTriggerEntry> triggers,
        IReadOnlyList<FlowMeta> flows,
        bool readOnly)
    {
        _variables = variables;
        _flows = flows;
        ReadOnly = readOnly;
        _triggers = triggers.Select(Clone).ToList();
        RebuildRows();
    }

    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;
    public IReadOnlyList<PlcVariableEntry> Variables => _variables;
    public ObservableCollection<PlcFlowTriggerRowViewModel> TriggerRows { get; } = [];

    [ObservableProperty] private PlcFlowTriggerRowViewModel? _selectedRow;

    public bool Accepted { get; private set; }

    public IReadOnlyList<PlcFlowTriggerEntry> Triggers => _triggers;

    public void AddTrigger(PlcFlowTriggerEntry entry)
    {
        _triggers.Add(entry);
        RebuildRows();
        SelectedRow = TriggerRows.LastOrDefault();
    }

    public bool UpdateTrigger(PlcFlowTriggerEntry entry)
    {
        var index = _triggers.FindIndex(t => t.Id == entry.Id);
        if (index < 0)
            return false;

        _triggers[index] = entry;
        RebuildRows();
        SelectedRow = TriggerRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        return true;
    }

    public string? RemoveSelectedTrigger()
    {
        if (SelectedRow == null)
            return "请先选择要删除的触发规则";

        _triggers.RemoveAll(t => t.Id == SelectedRow.Entry.Id);
        RebuildRows();
        return null;
    }

    public void Accept() => Accepted = true;

    private void RebuildRows()
    {
        TriggerRows.Clear();
        foreach (var trigger in _triggers)
            TriggerRows.Add(new PlcFlowTriggerRowViewModel(trigger, _variables, _flows));
    }

    private static PlcFlowTriggerEntry Clone(PlcFlowTriggerEntry entry) => new()
    {
        Id = entry.Id,
        VariableId = entry.VariableId,
        FromValue = entry.FromValue,
        ToValue = entry.ToValue,
        FlowId = entry.FlowId,
        Enabled = entry.Enabled,
    };
}
