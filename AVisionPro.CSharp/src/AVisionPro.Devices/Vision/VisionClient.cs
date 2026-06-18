using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AVisionPro.Devices.Vision;

internal sealed class VisionClient : IDisposable
{
    private const int HeartbeatIntervalMs = 5000;
    private const int ReconnectIntervalMs = 3000;

    private readonly object _stateLock = new();
    private readonly ConcurrentDictionary<string, (TaskCompletionSource<JsonObject> Tcs, string Command)> _pendingSync = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    private TcpClient? _tcpClient;
    private NetworkStream? _stream;
    private CancellationTokenSource? _lifetimeCts;
    private Task? _receiveTask;
    private Timer? _heartbeatTimer;
    private Timer? _reconnectTimer;

    private string _host = string.Empty;
    private ushort _port = 8888;
    private bool _isConnected;
    private bool _isConnecting;
    private bool _autoReconnectEnabled = true;
    private bool _userDisconnect;
    private string _lastError = string.Empty;
    private readonly StringBuilder _receiveBuffer = new();

    public event EventHandler? Connected;
    public event EventHandler? Disconnected;
    public event EventHandler<string>? ErrorOccurred;
    public event EventHandler<JsonObject>? ResponseReceived;
    public event EventHandler<string>? StatusChanged;

    public bool AutoReconnect
    {
        get
        {
            lock (_stateLock)
                return _autoReconnectEnabled;
        }
        set
        {
            lock (_stateLock)
            {
                _autoReconnectEnabled = value;
                if (!value)
                    _reconnectTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            }
        }
    }

    public bool IsConnected
    {
        get
        {
            lock (_stateLock)
                return _isConnected;
        }
    }

    public bool IsConnecting
    {
        get
        {
            lock (_stateLock)
                return _isConnecting;
        }
    }

    public string LastError
    {
        get
        {
            lock (_stateLock)
                return _lastError;
        }
    }

    public string ServerAddress
    {
        get
        {
            lock (_stateLock)
                return _host;
        }
    }

    public ushort ServerPort
    {
        get
        {
            lock (_stateLock)
                return _port;
        }
    }

    public void ConnectToServer(string host, ushort port)
    {
        lock (_stateLock)
        {
            _host = host;
            _port = port;
        }

        ConnectToServerInternal();
    }

    public void ConnectToServer()
    {
        ConnectToServerInternal();
    }

    public async Task<bool> WaitForConnectionAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (IsConnected)
            return true;

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler? onConnected = null;
        onConnected = (_, _) =>
        {
            Connected -= onConnected!;
            tcs.TrySetResult(true);
        };
        Connected += onConnected;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout);
            await tcs.Task.WaitAsync(cts.Token).ConfigureAwait(false);
            return IsConnected;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            Connected -= onConnected;
        }
    }

    public void Disconnect()
    {
        lock (_stateLock)
            _userDisconnect = true;

        _reconnectTimer?.Change(Timeout.Infinite, Timeout.Infinite);
        _heartbeatTimer?.Change(Timeout.Infinite, Timeout.Infinite);

        StopNetworkInternal();

        lock (_stateLock)
        {
            _isConnected = false;
            _isConnecting = false;
            _receiveBuffer.Clear();
        }

        StatusChanged?.Invoke(this, "已断开连接");
    }

    public async Task<string?> SendCommandAsync(string command, JsonObject parameters, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
        {
            var error = $"未连接到服务器，无法发送命令: {command}";
            ErrorOccurred?.Invoke(this, error);
            return null;
        }

        var requestId = GenerateRequestId();
        var request = new JsonObject
        {
            ["command"] = command,
            ["request_id"] = requestId,
        };

        if (parameters.Count > 0)
            request["params"] = parameters.DeepClone();

        await SendRequestAsync(request, cancellationToken).ConfigureAwait(false);
        return requestId;
    }

    public async Task<JsonObject?> SendCommandSyncAsync(string command, JsonObject parameters, int timeoutMs,
        CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
            return null;

        var requestId = await SendCommandAsync(command, parameters, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(requestId))
            return null;

        var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingSync[requestId] = (tcs, command);

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);
            return await tcs.Task.WaitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _pendingSync.TryRemove(requestId, out _);
            return null;
        }
        finally
        {
            _pendingSync.TryRemove(requestId, out _);
        }
    }

    public void ClearReceiveBuffer()
    {
        lock (_stateLock)
            _receiveBuffer.Clear();
    }

    public void Dispose()
    {
        Disconnect();
        _lifetimeCts?.Cancel();
        _lifetimeCts?.Dispose();
        _heartbeatTimer?.Dispose();
        _reconnectTimer?.Dispose();
        _sendLock.Dispose();
    }

    private void ConnectToServerInternal()
    {
        lock (_stateLock)
        {
            if (_isConnected)
                return;

            _userDisconnect = false;
            _isConnecting = true;
        }

        StatusChanged?.Invoke(this, "正在连接...");

        StopNetworkInternal();

        _lifetimeCts?.Cancel();
        _lifetimeCts?.Dispose();
        _lifetimeCts = new CancellationTokenSource();

        try
        {
            string host;
            ushort port;
            lock (_stateLock)
            {
                host = _host;
                port = _port;
            }

            var client = new TcpClient();
            client.ConnectAsync(host, port).GetAwaiter().GetResult();

            lock (_stateLock)
            {
                _tcpClient = client;
                _stream = client.GetStream();
            }

            OnConnected();
            _receiveTask = Task.Run(() => ReceiveLoopAsync(_lifetimeCts.Token));
        }
        catch (Exception ex)
        {
            lock (_stateLock)
            {
                _lastError = ex.Message;
                _isConnecting = false;
            }

            ErrorOccurred?.Invoke(this, ex.Message);
            StatusChanged?.Invoke(this, "连接错误");
            ScheduleReconnect();
        }
    }

    private void OnConnected()
    {
        lock (_stateLock)
        {
            _isConnected = true;
            _isConnecting = false;
            _lastError = string.Empty;
            _receiveBuffer.Clear();
        }

        EnsureHeartbeatTimer();
        _heartbeatTimer?.Change(HeartbeatIntervalMs, HeartbeatIntervalMs);

        Connected?.Invoke(this, EventArgs.Empty);
        StatusChanged?.Invoke(this, "已连接");
    }

    private void OnDisconnected()
    {
        var shouldReconnect = false;

        lock (_stateLock)
        {
            _isConnected = false;
            _isConnecting = false;
            _receiveBuffer.Clear();
            shouldReconnect = _autoReconnectEnabled && !_userDisconnect;
        }

        _heartbeatTimer?.Change(Timeout.Infinite, Timeout.Infinite);

        Disconnected?.Invoke(this, EventArgs.Empty);
        StatusChanged?.Invoke(this, "连接断开");

        if (shouldReconnect)
            ScheduleReconnect();

        lock (_stateLock)
            _userDisconnect = false;
    }

    private void ScheduleReconnect()
    {
        EnsureReconnectTimer();
        _reconnectTimer?.Change(ReconnectIntervalMs, Timeout.Infinite);
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var readBuffer = new byte[4096];

        try
        {
            NetworkStream? stream;
            lock (_stateLock)
                stream = _stream;

            while (!cancellationToken.IsCancellationRequested && stream != null)
            {
                var read = await stream.ReadAsync(readBuffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    break;

                var chunk = Encoding.UTF8.GetString(readBuffer, 0, read);
                lock (_stateLock)
                    _receiveBuffer.Append(chunk);

                ProcessBufferedResponses();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            lock (_stateLock)
                _lastError = ex.Message;
            ErrorOccurred?.Invoke(this, ex.Message);
            StatusChanged?.Invoke(this, "网络错误");
        }
        finally
        {
            StopNetworkInternal();
            OnDisconnected();
        }
    }

    private void ProcessBufferedResponses()
    {
        while (true)
        {
            string? line;
            lock (_stateLock)
            {
                var text = _receiveBuffer.ToString();
                var newlinePos = text.IndexOf('\n', StringComparison.Ordinal);
                if (newlinePos < 0)
                    return;

                line = text[..newlinePos];
                _receiveBuffer.Clear();
                _receiveBuffer.Append(text[(newlinePos + 1)..]);
            }

            if (string.IsNullOrEmpty(line))
                continue;

            ProcessResponseLine(line);
        }
    }

    private void ProcessResponseLine(string line)
    {
        try
        {
            var node = JsonNode.Parse(line);
            if (node is not JsonObject response)
            {
                ErrorOccurred?.Invoke(this, "响应不是有效的JSON对象");
                return;
            }

            var requestId = response["request_id"]?.GetValue<string>();
            if (!string.IsNullOrEmpty(requestId)
                && _pendingSync.TryGetValue(requestId, out var pending))
            {
                var cmd = response["command"]?.GetValue<string>();
                if (string.IsNullOrEmpty(cmd) || cmd == pending.Command)
                {
                    if (_pendingSync.TryRemove(requestId, out var removed))
                        removed.Tcs.TrySetResult(response);
                }
            }

            ResponseReceived?.Invoke(this, response);
        }
        catch (JsonException ex)
        {
            ErrorOccurred?.Invoke(this, $"JSON解析错误: {ex.Message}");
        }
    }

    private async Task SendRequestAsync(JsonObject request, CancellationToken cancellationToken)
    {
        var payload = request.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) + "\n";
        var bytes = Encoding.UTF8.GetBytes(payload);

        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            NetworkStream? stream;
            lock (_stateLock)
                stream = _stream;

            if (stream == null || !IsConnected)
                throw new InvalidOperationException("未连接到服务器");

            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private void StopNetworkInternal()
    {
        lock (_stateLock)
        {
            try
            {
                _stream?.Close();
            }
            catch
            {
            }

            try
            {
                _tcpClient?.Close();
            }
            catch
            {
            }

            _stream = null;
            _tcpClient = null;
        }
    }

    private void EnsureHeartbeatTimer()
    {
        _heartbeatTimer ??= new Timer(_ =>
        {
            if (!IsConnected)
                return;

            _ = SendCommandAsync("heartbeat", new JsonObject(), CancellationToken.None);
        }, null, Timeout.Infinite, Timeout.Infinite);
    }

    private void EnsureReconnectTimer()
    {
        _reconnectTimer ??= new Timer(_ => ConnectToServerInternal(), null, Timeout.Infinite, Timeout.Infinite);
    }

    private static string GenerateRequestId()
    {
        return $"req_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{Random.Shared.Next(1000, 9999)}";
    }
}
