using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices.Vision;

namespace AVisionPro.Devices;

public sealed class VisionClientManager : IVisionClientManager
{
    private readonly AppSettings _settings;
    private readonly ConcurrentDictionary<string, VisionClient> _clients = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _lastStatus = new(StringComparer.Ordinal);

    public VisionClientManager(AppSettings? settings = null) =>
        _settings = settings ?? AppSettings.Instance;

    public event EventHandler<VisionResponseEventArgs>? ResponseReceived;
    public event EventHandler<ConnectionsSummaryEventArgs>? ConnectionsSummaryChanged;
    public event EventHandler<ServerConnectionEventArgs>? ServerConnectionChanged;
    public event EventHandler<ServerStatusEventArgs>? ServerStatusChanged;

    public int ConnectedCount => _clients.Values.Count(client => client.IsConnected);
    public int ServerCount => _settings.VisionServers.Count;

    public bool IsConnected(string serverId) =>
        _clients.TryGetValue(serverId, out var client) && client.IsConnected;

    public bool IsConnecting(string serverId) =>
        _clients.TryGetValue(serverId, out var client) && client.IsConnecting;

    public string ConnectionStatusText(string serverId)
    {
        if (IsConnected(serverId))
            return "已连接";
        if (IsConnecting(serverId))
            return "连接中...";

        if (_lastStatus.TryGetValue(serverId, out var last)
            && (last.Contains("拒绝", StringComparison.Ordinal)
                || last.Contains("错误", StringComparison.Ordinal)
                || last.Contains("网络", StringComparison.Ordinal)))
        {
            return last;
        }

        return "未连接";
    }

    public void ConnectEnabledServers()
    {
        SyncServers();
        foreach (var server in _settings.VisionServers)
        {
            if (server.ConnectionEnabled && !string.IsNullOrEmpty(server.Id))
                ConnectServer(server.Id);
        }

        RaiseSummaryChanged();
    }

    public void ConnectServer(string serverId)
    {
        var server = FindServer(serverId);
        if (server == null || string.IsNullOrWhiteSpace(server.Host) || server.Port == 0)
            return;

        var client = EnsureClient(server)!;
        client.AutoReconnect = server.AutoReconnect;

        if (client.IsConnected
            && client.ServerAddress == server.Host
            && client.ServerPort == server.Port)
        {
            SetServerConnectionEnabled(serverId, true);
            return;
        }

        if (client.IsConnected)
            client.Disconnect();

        client.ConnectToServer(server.Host, server.Port);
        SetLastStatus(serverId, "正在连接...");
        SetServerConnectionEnabled(serverId, true);
    }

    public void ConnectAll()
    {
        foreach (var server in _settings.VisionServers)
        {
            if (!string.IsNullOrEmpty(server.Id))
                ConnectServer(server.Id);
        }
    }

    public void DisconnectServer(string serverId)
    {
        if (_clients.TryGetValue(serverId, out var client))
            client.Disconnect();

        SetLastStatus(serverId, "已断开连接");
        SetServerConnectionEnabled(serverId, false);
    }

    public void DisconnectAll()
    {
        foreach (var server in _settings.VisionServers)
        {
            if (!string.IsNullOrEmpty(server.Id))
                DisconnectServer(server.Id);
        }

        RaiseSummaryChanged();
    }

    public void SyncServers()
    {
        var validIds = _settings.VisionServers
            .Select(server => server.Id)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var id in _clients.Keys.ToList())
        {
            if (validIds.Contains(id))
                continue;

            if (_clients.TryRemove(id, out var client))
            {
                client.Disconnect();
                client.Dispose();
            }

            _lastStatus.TryRemove(id, out _);
        }

        foreach (var server in _settings.VisionServers)
        {
            if (server.ConnectionEnabled && !string.IsNullOrEmpty(server.Id))
                ConnectServer(server.Id);
        }

        RaiseSummaryChanged();
    }

    public async Task<VisionConnectResult> EnsureServerConnectedAsync(string serverId, CancellationToken cancellationToken = default)
    {
        var server = FindServer(serverId);
        if (server == null)
            return new VisionConnectResult { Ok = false, Error = "视觉服务器不存在" };

        var client = EnsureClient(server);
        if (client == null)
            return new VisionConnectResult { Ok = false, Error = "视觉客户端不可用" };

        if (client.IsConnected
            && client.ServerAddress == server.Host
            && client.ServerPort == server.Port)
        {
            return new VisionConnectResult { Ok = true };
        }

        ConnectServer(server.Id);

        var connected = await client.WaitForConnectionAsync(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
        if (!connected)
            return new VisionConnectResult { Ok = false, Error = $"连接 {server.DisplayText} 超时" };

        return new VisionConnectResult { Ok = true };
    }

    public async Task<string?> SendCommandAsync(string serverId, string command, JsonObject parameters,
        CancellationToken cancellationToken = default)
    {
        var client = ClientForServer(serverId);
        if (client == null)
            return null;

        return await client.SendCommandAsync(command, parameters, cancellationToken).ConfigureAwait(false);
    }

    public async Task<VisionSyncResult> SendCommandSyncAsync(string serverId, string command, JsonObject parameters, int timeoutMs,
        CancellationToken cancellationToken = default)
    {
        var client = ClientForServer(serverId);
        if (client == null)
            return new VisionSyncResult { Ok = false, Error = "视觉客户端不可用" };

        var response = await client.SendCommandSyncAsync(command, parameters, timeoutMs, cancellationToken).ConfigureAwait(false);
        if (response == null)
            return new VisionSyncResult { Ok = false, Error = "视觉命令超时" };

        return new VisionSyncResult { Ok = true, Response = response };
    }

    public void ClearServerReceiveBuffer(string serverId)
    {
        if (_clients.TryGetValue(serverId, out var client))
            client.ClearReceiveBuffer();
    }

    public void SetServerConnectionEnabled(string serverId, bool enabled, bool persist = true)
    {
        if (!persist)
            return;

        var servers = _settings.VisionServers.Select(CloneServer).ToList();
        var changed = false;
        foreach (var server in servers)
        {
            if (server.Id != serverId || server.ConnectionEnabled == enabled)
                continue;

            server.ConnectionEnabled = enabled;
            changed = true;
            break;
        }

        if (!changed)
            return;

        _settings.SetVisionServers(servers);
        _settings.SaveVisionServers();
    }

    private VisionClient? ClientForServer(string serverId)
    {
        var server = FindServer(serverId);
        return server == null ? null : EnsureClient(server);
    }

    private VisionClient? EnsureClient(VisionServerEntry server)
    {
        return _clients.GetOrAdd(server.Id, _ =>
        {
            var client = new VisionClient();
            WireClient(client, server.Id);
            return client;
        });
    }

    private VisionServerEntry? FindServer(string serverId) => _settings.ServerById(serverId);

    private void WireClient(VisionClient client, string serverId)
    {
        client.Connected += (_, _) =>
        {
            SetLastStatus(serverId, "已连接");
            ServerConnectionChanged?.Invoke(this, new ServerConnectionEventArgs { ServerId = serverId, Connected = true });
            RaiseSummaryChanged();
        };

        client.Disconnected += (_, _) =>
        {
            if (_lastStatus.TryGetValue(serverId, out var last)
                && (last == "已连接" || last == "正在连接..."))
            {
                SetLastStatus(serverId, "未连接");
            }

            ServerConnectionChanged?.Invoke(this, new ServerConnectionEventArgs { ServerId = serverId, Connected = false });
            RaiseSummaryChanged();
        };

        client.StatusChanged += (_, status) => SetLastStatus(serverId, status);

        client.ErrorOccurred += (_, _) =>
        {
            if (!client.IsConnected && !client.IsConnecting)
            {
                SetLastStatus(serverId, client.LastError);
                ServerConnectionChanged?.Invoke(this, new ServerConnectionEventArgs { ServerId = serverId, Connected = false });
                RaiseSummaryChanged();
            }
        };

        client.ResponseReceived += (_, response) =>
        {
            ResponseReceived?.Invoke(this, new VisionResponseEventArgs
            {
                ServerId = serverId,
                Response = response,
            });
        };
    }

    private void SetLastStatus(string serverId, string statusText)
    {
        _lastStatus[serverId] = statusText;
        ServerStatusChanged?.Invoke(this, new ServerStatusEventArgs { ServerId = serverId, StatusText = statusText });
    }

    private void RaiseSummaryChanged() =>
        ConnectionsSummaryChanged?.Invoke(this, new ConnectionsSummaryEventArgs(ConnectedCount, ServerCount));

    private static VisionServerEntry CloneServer(VisionServerEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        Host = entry.Host,
        Port = entry.Port,
        AutoReconnect = entry.AutoReconnect,
        ConnectionEnabled = entry.ConnectionEnabled,
    };
}

public sealed class ConnectionsSummaryEventArgs : EventArgs
{
    public ConnectionsSummaryEventArgs(int connectedCount, int totalCount)
    {
        ConnectedCount = connectedCount;
        TotalCount = totalCount;
    }

    public int ConnectedCount { get; }
    public int TotalCount { get; }
}

public sealed class ServerConnectionEventArgs : EventArgs
{
    public required string ServerId { get; init; }
    public bool Connected { get; init; }
}

public sealed class ServerStatusEventArgs : EventArgs
{
    public required string ServerId { get; init; }
    public required string StatusText { get; init; }
}
