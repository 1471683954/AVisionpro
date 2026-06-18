using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.Devices;

public sealed class PlcClient : IPlcClient
{
    private readonly AppSettings _settings;
    private bool _connected;
    private bool _connecting;
    private string _connectedIp = string.Empty;
    private string _lastStatus = "未连接";

    public PlcClient(AppSettings? settings = null) =>
        _settings = settings ?? AppSettings.Instance;

    public event EventHandler<bool>? ConnectionChanged;
    public event EventHandler<PlcStatusEventArgs>? StatusChanged;

    public bool IsConnected => _connected;
    public bool IsConnecting => _connecting;
    public string ConnectedIp => _connectedIp;

    public string ConnectionStatusText =>
        _connected ? $"已连接 {_connectedIp}" : _lastStatus;

    public bool Connect(out string? errorMessage)
    {
        errorMessage = null;
        var ip = _settings.PlcIp.Trim();
        if (string.IsNullOrEmpty(ip))
        {
            errorMessage = "PLC IP 未配置";
            SetConnected(false, string.Empty, "未连接");
            return false;
        }

        _connecting = true;
        SetLastStatus("正在连接...");

        // 占位实现：记录目标地址并标记为已连接，后续可替换为真实 S7 通信。
        SetConnected(true, ip, $"已连接 {ip}");
        _connecting = false;
        return true;
    }

    public void Disconnect()
    {
        if (!_connected && !_connecting)
        {
            SetLastStatus("未连接");
            return;
        }

        _connecting = false;
        SetConnected(false, string.Empty, "未连接");
    }

    public bool ReadVariable(PlcVariableEntry entry, out string value, out string? errorMessage)
    {
        value = string.Empty;
        if (!_connected)
        {
            errorMessage = "PLC 未连接";
            return false;
        }

        errorMessage = null;
        value = "0";
        return true;
    }

    public bool WriteVariable(PlcVariableEntry entry, string value, out string? errorMessage)
    {
        if (!_connected)
        {
            errorMessage = "PLC 未连接";
            return false;
        }

        errorMessage = null;
        return true;
    }

    public void SetConnectionEnabled(bool enabled, bool persist = true)
    {
        if (!persist)
            return;

        _settings.SetPlcConnection(
            _settings.PlcIp,
            _settings.PlcRack,
            _settings.PlcSlot,
            _settings.PlcDbNumber,
            _settings.PlcPollIntervalMs,
            enabled);
        _settings.SavePlcConnection();
    }

    private void SetConnected(bool connected, string ip, string statusText)
    {
        if (_connected == connected && _connectedIp == ip && _lastStatus == statusText)
            return;

        _connected = connected;
        _connectedIp = ip;
        _lastStatus = statusText;
        ConnectionChanged?.Invoke(this, connected);
        StatusChanged?.Invoke(this, new PlcStatusEventArgs { StatusText = statusText, Connected = connected });
    }

    private void SetLastStatus(string statusText)
    {
        if (_connected)
            return;

        _lastStatus = statusText;
        StatusChanged?.Invoke(this, new PlcStatusEventArgs { StatusText = statusText, Connected = false });
    }
}

public sealed class PlcStatusEventArgs : EventArgs
{
    public required string StatusText { get; init; }
    public bool Connected { get; init; }
}
