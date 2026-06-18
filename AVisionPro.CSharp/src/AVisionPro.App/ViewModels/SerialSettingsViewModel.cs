using System.Collections.ObjectModel;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class SerialSettingsViewModel : ViewModelBase
{
    private readonly AppSettings _settings;
    private readonly List<SerialPortEntry> _ports = [];

    public SerialSettingsViewModel(AppSettings settings, SerialService serial, bool readOnly)
    {
        _settings = settings;
        Serial = serial;
        ReadOnly = readOnly;

        foreach (var port in settings.SerialPorts)
            _ports.Add(Clone(port));

        RebuildRows();
        UpdateSummary();
        UpdateConnectionButtons();

        Serial.PortConnectionChanged += OnPortConnectionChanged;
        Serial.PortStatusChanged += OnPortStatusChanged;
        Serial.ConnectionsSummaryChanged += OnSerialSummaryChanged;
    }

    public SerialService Serial { get; }
    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;

    public ObservableCollection<SerialPortRowViewModel> PortRows { get; } = [];

    [ObservableProperty] private SerialPortRowViewModel? _selectedRow;

    [ObservableProperty] private string _statusSummaryText = "0/0 已连接";

    [ObservableProperty] private bool _canConnectAll;

    [ObservableProperty] private bool _canDisconnectAll;

    public bool Accepted { get; private set; }

    public void TogglePortConnection(string portId)
    {
        if (ReadOnly)
            return;

        PersistWorkingCopy();
        if (Serial.IsConnected(portId) || Serial.IsConnecting(portId))
            Serial.DisconnectPort(portId);
        else
            Serial.ConnectPort(portId);

        RefreshRow(portId);
        UpdateSummary();
        UpdateConnectionButtons();
    }

    public void AddPort(SerialPortEntry entry)
    {
        _ports.Add(entry);
        RebuildRows();
        SelectedRow = PortRows.LastOrDefault();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    public bool UpdatePort(SerialPortEntry entry)
    {
        var index = _ports.FindIndex(p => p.Id == entry.Id);
        if (index < 0)
            return false;

        var wasConnected = Serial.IsConnected(entry.Id);
        _ports[index] = entry;
        PersistWorkingCopy();
        Serial.SyncPorts();

        if (entry.ConnectionEnabled || wasConnected)
            Serial.ConnectPort(entry.Id);

        RebuildRows();
        SelectedRow = PortRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        UpdateSummary();
        UpdateConnectionButtons();
        return true;
    }

    public string? RemoveSelectedPort()
    {
        if (SelectedRow == null)
            return "请先选择要删除的串口";

        if (_ports.Count <= 1)
            return "至少保留一个串口";

        var port = SelectedRow.Entry;
        Serial.DisconnectPort(port.Id);
        _ports.RemoveAll(p => p.Id == port.Id);
        PersistWorkingCopy();
        Serial.SyncPorts();
        RebuildRows();
        UpdateSummary();
        UpdateConnectionButtons();
        return null;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ConnectAll()
    {
        PersistWorkingCopy();
        Serial.ConnectAll();
        RefreshAllRows();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void DisconnectAll()
    {
        Serial.DisconnectAll();
        RefreshAllRows();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Save()
    {
        if (_ports.Count == 0)
            return;

        EnsurePortIds();
        _settings.SetSerialPorts(_ports);
        _settings.SaveSerialPorts();
        Serial.SyncPorts();
        Accepted = true;
    }

    public void Cancel() => Accepted = false;

    public void RefreshAllRows()
    {
        foreach (var row in PortRows)
            row.RefreshStatus(Serial);
    }

    private void RebuildRows()
    {
        PortRows.Clear();
        foreach (var port in _ports)
            PortRows.Add(new SerialPortRowViewModel(this, port));
    }

    private void RefreshRow(string portId)
    {
        var row = PortRows.FirstOrDefault(r => r.Entry.Id == portId);
        row?.RefreshStatus(Serial);
    }

    private void PersistWorkingCopy()
    {
        EnsurePortIds();
        _settings.SetSerialPorts(_ports);
        _settings.SaveSerialPorts();
    }

    private void EnsurePortIds()
    {
        foreach (var port in _ports)
        {
            if (string.IsNullOrEmpty(port.Id))
                port.Id = Guid.NewGuid().ToString("N");
        }
    }

    private void UpdateSummary() =>
        StatusSummaryText = $"{Serial.ConnectedCount}/{PortRows.Count} 已连接";

    private void UpdateConnectionButtons()
    {
        var total = PortRows.Count;
        var connected = Serial.ConnectedCount;
        var activeOrConnecting = PortRows.Count(r =>
            Serial.IsConnected(r.Entry.Id) || Serial.IsConnecting(r.Entry.Id));

        CanConnectAll = CanEdit && connected < total;
        CanDisconnectAll = CanEdit && activeOrConnecting > 0;
    }

    private void OnPortConnectionChanged(object? sender, PortConnectionEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshRow(e.PortId);
            UpdateSummary();
            UpdateConnectionButtons();
        });
    }

    private void OnPortStatusChanged(object? sender, PortStatusEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshRow(e.PortId);
            UpdateConnectionButtons();
        });
    }

    private void OnSerialSummaryChanged(object? sender, ConnectionsSummaryEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            StatusSummaryText = $"{e.ConnectedCount}/{e.TotalCount} 已连接";
            UpdateConnectionButtons();
        });
    }

    private static SerialPortEntry Clone(SerialPortEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        PortName = entry.PortName,
        BaudRate = entry.BaudRate,
        DataBits = entry.DataBits,
        Parity = entry.Parity,
        StopBits = entry.StopBits,
        FlowControl = entry.FlowControl,
        ConnectionEnabled = entry.ConnectionEnabled,
        CurrentAngle = entry.CurrentAngle,
    };
}
