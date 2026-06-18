using System.Collections.ObjectModel;
using Avalonia.Media;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class PlcSettingsViewModel : ViewModelBase
{
    private static readonly StringComparer VariableNameComparer = StringComparer.OrdinalIgnoreCase;

    private readonly AppSettings _settings;
    private readonly List<PlcVariableEntry> _variables = [];
    private readonly Dictionary<string, string> _valueCache = new(StringComparer.Ordinal);

    public PlcSettingsViewModel(AppSettings settings, PlcClient plc, bool readOnly)
    {
        _settings = settings;
        Plc = plc;
        ReadOnly = readOnly;
        Ip = settings.PlcIp;
        Rack = settings.PlcRack;
        Slot = settings.PlcSlot;
        PollIntervalMs = settings.PlcPollIntervalMs;
        ConnectionEnabled = settings.PlcConnectionEnabled;

        foreach (var variable in settings.PlcVariables)
            _variables.Add(CloneVariable(variable));

        RebuildVariableRows();
        UpdateConnectionUi();

        Plc.ConnectionChanged += OnPlcConnectionChanged;
        Plc.StatusChanged += OnPlcStatusChanged;

        if (ConnectionEnabled && !Plc.IsConnected)
            ConnectPlc();
    }

    public PlcClient Plc { get; }
    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;

    [ObservableProperty] private string _ip = string.Empty;
    [ObservableProperty] private int _rack;
    [ObservableProperty] private int _slot;
    [ObservableProperty] private int _pollIntervalMs;
    [ObservableProperty] private bool _connectionEnabled;
    [ObservableProperty] private string _connectionToggleText = "连接已关闭";
    [ObservableProperty] private string _connectionStatusText = "未连接";
    [ObservableProperty] private IBrush _connectionStatusForeground = new SolidColorBrush(Color.Parse("#9aa8b8"));
    [ObservableProperty] private string _writeValue = string.Empty;

    public ObservableCollection<PlcVariableRowViewModel> VariableRows { get; } = [];

    [ObservableProperty] private PlcVariableRowViewModel? _selectedVariable;

    public bool Accepted { get; private set; }

    public string? LastSaveError { get; private set; }

    public IReadOnlyList<PlcVariableEntry> Variables => _variables;

    public IReadOnlyList<PlcFlowTriggerEntry> FlowTriggers => _settings.PlcFlowTriggers;

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ToggleConnection()
    {
        ConnectionEnabled = !ConnectionEnabled;
        PersistConnectionSettings();
        UpdateConnectionToggleUi();

        if (ConnectionEnabled)
            ConnectPlc();
        else
            Plc.Disconnect();

        UpdateConnectionUi();
    }

    public string? ValidateVariableName(string name, string? excludeId = null)
    {
        var trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return "请输入变量名";

        if (_variables.Any(variable =>
                !string.Equals(variable.Id, excludeId, StringComparison.Ordinal)
                && VariableNameComparer.Equals(variable.Name, trimmed)))
            return "变量名已存在";

        return null;
    }

    public string CreateUniqueVariableName(string prefix = "变量")
    {
        var index = 1;
        while (_variables.Any(variable => VariableNameComparer.Equals(variable.Name, $"{prefix}{index}")))
            index++;

        return $"{prefix}{index}";
    }

    public string? AddVariable(PlcVariableEntry entry)
    {
        var error = ValidateVariableName(entry.Name);
        if (error != null)
            return error;

        _variables.Add(entry);
        RebuildVariableRows();
        SelectedVariable = VariableRows.LastOrDefault();
        return null;
    }

    public string? UpdateVariable(PlcVariableEntry entry)
    {
        var index = _variables.FindIndex(v => v.Id == entry.Id);
        if (index < 0)
            return "变量不存在";

        var error = ValidateVariableName(entry.Name, entry.Id);
        if (error != null)
            return error;

        _variables[index] = entry;
        var row = VariableRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        if (row != null)
        {
            row.UpdateEntry(entry);
            SelectedVariable = row;
        }
        else
        {
            RebuildVariableRows();
            SelectedVariable = VariableRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        }

        return null;
    }

    public string? RemoveSelectedVariable()
    {
        if (SelectedVariable == null)
            return "请先选择要删除的变量";

        var entry = SelectedVariable.Entry;
        _valueCache.Remove(entry.Id);
        _variables.RemoveAll(v => v.Id == entry.Id);
        RebuildVariableRows();
        return null;
    }

    public string? MoveSelectedVariable(int delta)
    {
        if (ReadOnly)
            return "当前为只读模式";

        if (SelectedVariable == null)
            return "请先选择要移动的变量";

        var index = _variables.FindIndex(v => v.Id == SelectedVariable.Entry.Id);
        if (index < 0)
            return "变量不存在";

        var target = index + delta;
        if (target < 0 || target >= _variables.Count)
            return null;

        var entry = _variables[index];
        _variables.RemoveAt(index);
        _variables.Insert(target, entry);
        RebuildVariableRows();
        SelectedVariable = VariableRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        return null;
    }

    public string? ReadSelectedVariable(out string? value)
    {
        value = null;
        if (SelectedVariable == null)
            return "请先选择要读取的变量";

        if (!Plc.ReadVariable(SelectedVariable.Entry, out var readValue, out var error))
            return error ?? "读取失败";

        value = readValue;
        SetVariableValue(SelectedVariable.Entry.Id, readValue);
        return null;
    }

    public string? WriteSelectedVariable()
    {
        if (ReadOnly)
            return "当前为只读模式";

        if (SelectedVariable == null)
            return "请先选择要写入的变量";

        if (!Plc.WriteVariable(SelectedVariable.Entry, WriteValue, out var error))
            return error ?? "写入失败";

        SetVariableValue(SelectedVariable.Entry.Id, WriteValue);
        return null;
    }

    public (int SuccessCount, int TotalCount, string? Error) ReadAllVariables()
    {
        if (!Plc.IsConnected)
            return (0, _variables.Count, "PLC 未连接");

        var success = 0;
        foreach (var entry in _variables)
        {
            if (Plc.ReadVariable(entry, out var value, out _))
            {
                SetVariableValue(entry.Id, value);
                success++;
            }
        }

        return (success, _variables.Count, null);
    }

    public void SaveFlowTriggers(IReadOnlyList<PlcFlowTriggerEntry> triggers)
    {
        _settings.SetPlcFlowTriggers(triggers);
        _settings.SavePlcFlowTriggers();
    }

    [RelayCommand]
    private void Save()
    {
        LastSaveError = null;
        if (ReadOnly)
        {
            Accepted = false;
            return;
        }

        if (ValidateAllVariableNames() is { } duplicateError)
        {
            LastSaveError = duplicateError;
            Accepted = false;
            return;
        }

        PersistAllSettings();
        if (ConnectionEnabled && !Plc.IsConnected)
            ConnectPlc();
        else if (!ConnectionEnabled && Plc.IsConnected)
            Plc.Disconnect();

        Accepted = true;
    }

    [RelayCommand]
    private void Cancel() => Accepted = false;

    private void ConnectPlc()
    {
        if (string.IsNullOrWhiteSpace(Ip))
            return;

        PersistConnectionSettings();
        Plc.Connect(out _);
        UpdateConnectionUi();
    }

    private void PersistConnectionSettings()
    {
        _settings.SetPlcConnection(Ip, Rack, Slot, _settings.PlcDbNumber, PollIntervalMs, ConnectionEnabled);
        _settings.SavePlcConnection();
    }

    private void PersistAllSettings()
    {
        _settings.SetPlcConnection(Ip, Rack, Slot, _settings.PlcDbNumber, PollIntervalMs, ConnectionEnabled);
        _settings.SetPlcVariables(_variables);
        _settings.SavePlcConnection();
        _settings.SavePlcVariables();
    }

    private string? ValidateAllVariableNames()
    {
        var seen = new HashSet<string>(VariableNameComparer);
        foreach (var variable in _variables)
        {
            var name = variable.Name.Trim();
            if (string.IsNullOrEmpty(name))
                return "存在空的变量名";

            if (!seen.Add(name))
                return $"变量名重复: {name}";
        }

        return null;
    }

    private void SetVariableValue(string id, string value)
    {
        _valueCache[id] = value;
        var row = VariableRows.FirstOrDefault(r => r.Entry.Id == id);
        if (row != null)
            row.CurrentValue = value;
    }

    private void RebuildVariableRows()
    {
        VariableRows.Clear();
        foreach (var variable in _variables)
        {
            _valueCache.TryGetValue(variable.Id, out var value);
            VariableRows.Add(new PlcVariableRowViewModel(variable, value ?? string.Empty));
        }
    }

    private void UpdateConnectionToggleUi() =>
        ConnectionToggleText = ConnectionEnabled ? "连接已开启" : "连接已关闭";

    private void UpdateConnectionUi()
    {
        if (Plc.IsConnected)
        {
            ConnectionStatusText = $"已连接 {Plc.ConnectedIp}";
            ConnectionStatusForeground = new SolidColorBrush(Color.Parse("#5dd39e"));
        }
        else
        {
            ConnectionStatusText = Plc.IsConnecting ? "正在连接..." : "未连接";
            ConnectionStatusForeground = new SolidColorBrush(
                Plc.IsConnecting ? Color.Parse("#ffd060") : Color.Parse("#9aa8b8"));
        }

        UpdateConnectionToggleUi();
    }

    private void OnPlcConnectionChanged(object? sender, bool connected)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            ConnectionEnabled = connected;
            UpdateConnectionUi();
        });
    }

    private void OnPlcStatusChanged(object? sender, PlcStatusEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(UpdateConnectionUi);
    }

    private static PlcVariableEntry CloneVariable(PlcVariableEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        DbNumber = entry.DbNumber,
        Offset = entry.Offset,
        ByteSize = entry.ByteSize,
        DataType = entry.DataType,
    };
}
