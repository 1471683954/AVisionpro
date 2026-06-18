using System.Collections.Concurrent;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.Devices.Serial;

public sealed class SerialClientManager
{
    private static readonly Lazy<SerialClientManager> InstanceLazy = new(() => new SerialClientManager());
    public static SerialClientManager Instance => InstanceLazy.Value;

    private readonly AppSettings _settings;
    private readonly ConcurrentDictionary<string, SerialClient> _clients = new();

    public SerialClientManager(AppSettings? settings = null)
    {
        _settings = settings ?? AppSettings.Instance;
    }

    public event EventHandler<(string PortId, bool Connected)>? PortConnectionChanged;
    public event EventHandler<(string PortId, byte[] Data)>? PortDataReceived;
    public event EventHandler<(int ConnectedCount, int TotalCount)>? ConnectionsSummaryChanged;

    public void SyncPorts()
    {
        var validIds = _settings.SerialPorts.Select(p => p.Id).ToHashSet();

        foreach (var id in _clients.Keys.ToList())
        {
            if (validIds.Contains(id))
                continue;

            if (_clients.TryRemove(id, out var client))
            {
                client.ClosePort();
                client.Dispose();
            }
        }

        UpdateSummary();
    }

    public void ConnectEnabledPorts()
    {
        SyncPorts();
        foreach (var entry in _settings.SerialPorts)
        {
            if (entry.ConnectionEnabled)
                ConnectPort(entry.Id);
        }
    }

    public SerialClient? ClientForPort(string portId)
    {
        var entry = FindPort(portId);
        if (entry == null)
            return null;
        return EnsureClient(entry);
    }

    public bool IsConnected(string portId) =>
        _clients.TryGetValue(portId, out var client) && client.IsConnected;

    public string ConnectionStatusText(string portId) =>
        IsConnected(portId) ? "已连接" : "未连接";

    public int ConnectedCount() => _clients.Values.Count(c => c.IsConnected);

    public int PortCount() => _settings.SerialPorts.Count;

    public void ConnectPort(string portId)
    {
        var entry = FindPort(portId);
        if (entry == null || string.IsNullOrWhiteSpace(entry.PortName))
            return;

        var client = EnsureClient(entry)!;

        if (client.IsConnected && client.PortName == entry.PortName)
            return;

        if (client.IsConnected)
            client.ClosePort();

        if (!client.OpenPort(entry.PortName,
                entry.BaudRate,
                entry.DataBits,
                entry.Parity,
                entry.StopBits,
                entry.FlowControl,
                out _))
        {
            PortConnectionChanged?.Invoke(this, (portId, false));
            UpdateSummary();
            return;
        }

        SetPortConnectionEnabled(portId, true);
        PortConnectionChanged?.Invoke(this, (portId, true));
        UpdateSummary();
    }

    public void DisconnectPort(string portId)
    {
        if (_clients.TryGetValue(portId, out var client))
            client.ClosePort();

        SetPortConnectionEnabled(portId, false);
        PortConnectionChanged?.Invoke(this, (portId, false));
        UpdateSummary();
    }

    public void ConnectAll()
    {
        foreach (var entry in _settings.SerialPorts)
            ConnectPort(entry.Id);
    }

    public void DisconnectAll()
    {
        foreach (var entry in _settings.SerialPorts)
            DisconnectPort(entry.Id);
    }

    private SerialClient EnsureClient(SerialPortEntry entry)
    {
        return _clients.GetOrAdd(entry.Id, id =>
        {
            var client = new SerialClient { PortId = id };
            WireClient(client, id);
            return client;
        });
    }

    private SerialPortEntry? FindPort(string portId) => _settings.SerialPortById(portId);

    private void WireClient(SerialClient client, string portId)
    {
        client.ConnectionChanged += (_, connected) =>
        {
            PortConnectionChanged?.Invoke(this, (portId, connected));
            UpdateSummary();
        };

        client.DataReceived += (_, data) =>
            PortDataReceived?.Invoke(this, (portId, data));
    }

    private void UpdateSummary() =>
        ConnectionsSummaryChanged?.Invoke(this, (ConnectedCount(), PortCount()));

    private static void SetPortConnectionEnabled(string portId, bool enabled)
    {
        var entry = AppSettings.Instance.SerialPortById(portId);
        if (entry != null)
            entry.ConnectionEnabled = enabled;
    }
}
