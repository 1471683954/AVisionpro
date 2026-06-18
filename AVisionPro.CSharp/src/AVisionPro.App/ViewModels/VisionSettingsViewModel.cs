using System.Collections.ObjectModel;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class VisionSettingsViewModel : ViewModelBase
{
    private readonly AppSettings _settings;
    private readonly List<VisionServerEntry> _servers = [];

    public VisionSettingsViewModel(AppSettings settings, VisionClientManager vision, bool readOnly)
    {
        _settings = settings;
        Vision = vision;
        ReadOnly = readOnly;

        foreach (var server in settings.VisionServers)
            _servers.Add(Clone(server));

        RebuildRows();
        UpdateSummary();
        UpdateConnectionButtons();

        Vision.ServerConnectionChanged += OnVisionConnectionChanged;
        Vision.ServerStatusChanged += OnVisionStatusChanged;
        Vision.ConnectionsSummaryChanged += OnVisionSummaryChanged;
    }

    public VisionClientManager Vision { get; }
    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;

    public ObservableCollection<VisionServerRowViewModel> ServerRows { get; } = [];

    [ObservableProperty] private VisionServerRowViewModel? _selectedRow;

    [ObservableProperty] private string _statusSummaryText = "0/0 已连接";

    [ObservableProperty] private bool _canConnectAll;

    [ObservableProperty] private bool _canDisconnectAll;

    public bool Accepted { get; private set; }

    public void ToggleServerConnection(string serverId)
    {
        if (ReadOnly)
            return;

        PersistWorkingCopy();
        if (Vision.IsConnected(serverId) || Vision.IsConnecting(serverId))
            Vision.DisconnectServer(serverId);
        else
            Vision.ConnectServer(serverId);

        RefreshRow(serverId);
        UpdateSummary();
        UpdateConnectionButtons();
    }

    public void AddServer(VisionServerEntry entry)
    {
        _servers.Add(entry);
        RebuildRows();
        SelectedRow = ServerRows.LastOrDefault();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    public bool UpdateServer(VisionServerEntry entry)
    {
        var index = _servers.FindIndex(s => s.Id == entry.Id);
        if (index < 0)
            return false;

        var wasConnected = Vision.IsConnected(entry.Id);
        _servers[index] = entry;
        PersistWorkingCopy();
        Vision.SyncServers();

        if (entry.ConnectionEnabled || wasConnected)
            Vision.ConnectServer(entry.Id);

        RebuildRows();
        SelectedRow = ServerRows.FirstOrDefault(r => r.Entry.Id == entry.Id);
        UpdateSummary();
        UpdateConnectionButtons();
        return true;
    }

    public string? RemoveSelectedServer()
    {
        if (SelectedRow == null)
            return "请先选择要删除的服务器";

        if (_servers.Count <= 1)
            return "至少保留一个视觉服务器";

        var server = SelectedRow.Entry;
        Vision.DisconnectServer(server.Id);
        _servers.RemoveAll(s => s.Id == server.Id);
        PersistWorkingCopy();
        Vision.SyncServers();
        RebuildRows();
        UpdateSummary();
        UpdateConnectionButtons();
        return null;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ConnectAll()
    {
        PersistWorkingCopy();
        Vision.ConnectAll();
        RefreshAllRows();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void DisconnectAll()
    {
        Vision.DisconnectAll();
        RefreshAllRows();
        UpdateSummary();
        UpdateConnectionButtons();
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Save()
    {
        if (_servers.Count == 0)
            return;

        EnsureServerIds();
        _settings.SetVisionServers(_servers);
        _settings.SaveVisionServers();
        Vision.SyncServers();
        Accepted = true;
    }

    public void Cancel() => Accepted = false;

    public void RefreshAllRows()
    {
        foreach (var row in ServerRows)
            row.RefreshStatus(Vision);
    }

    private void RebuildRows()
    {
        ServerRows.Clear();
        foreach (var server in _servers)
            ServerRows.Add(new VisionServerRowViewModel(this, server));
    }

    private void RefreshRow(string serverId)
    {
        var row = ServerRows.FirstOrDefault(r => r.Entry.Id == serverId);
        row?.RefreshStatus(Vision);
    }

    private void PersistWorkingCopy()
    {
        EnsureServerIds();
        _settings.SetVisionServers(_servers);
        _settings.SaveVisionServers();
    }

    private void EnsureServerIds()
    {
        foreach (var server in _servers)
        {
            if (string.IsNullOrEmpty(server.Id))
                server.Id = Guid.NewGuid().ToString("N");
        }
    }

    private void UpdateSummary() =>
        StatusSummaryText = $"{Vision.ConnectedCount}/{ServerRows.Count} 已连接";

    private void UpdateConnectionButtons()
    {
        var total = ServerRows.Count;
        var connected = Vision.ConnectedCount;
        var activeOrConnecting = ServerRows.Count(r =>
            Vision.IsConnected(r.Entry.Id) || Vision.IsConnecting(r.Entry.Id));

        CanConnectAll = CanEdit && connected < total;
        CanDisconnectAll = CanEdit && activeOrConnecting > 0;
    }

    private void OnVisionConnectionChanged(object? sender, ServerConnectionEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshRow(e.ServerId);
            UpdateSummary();
            UpdateConnectionButtons();
        });
    }

    private void OnVisionStatusChanged(object? sender, ServerStatusEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshRow(e.ServerId);
            UpdateConnectionButtons();
        });
    }

    private void OnVisionSummaryChanged(object? sender, ConnectionsSummaryEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            StatusSummaryText = $"{e.ConnectedCount}/{e.TotalCount} 已连接";
            UpdateConnectionButtons();
        });
    }

    private static VisionServerEntry Clone(VisionServerEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        Host = entry.Host,
        Port = entry.Port,
        AutoReconnect = entry.AutoReconnect,
        ConnectionEnabled = entry.ConnectionEnabled,
    };
}
