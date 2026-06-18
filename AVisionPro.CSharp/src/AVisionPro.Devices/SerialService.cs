using System.Collections.Concurrent;
using System.IO.Ports;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.Devices;

public sealed class SerialService : ISerialService
{
    private readonly AppSettings _settings;
    private readonly ConcurrentDictionary<string, bool> _connected = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, bool> _connecting = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _lastStatus = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SerialPort> _ports = new(StringComparer.Ordinal);

    public SerialService(AppSettings? settings = null) =>
        _settings = settings ?? AppSettings.Instance;

    public event EventHandler<ConnectionsSummaryEventArgs>? ConnectionsSummaryChanged;
    public event EventHandler<PortConnectionEventArgs>? PortConnectionChanged;
    public event EventHandler<PortStatusEventArgs>? PortStatusChanged;

    public int ConnectedCount => _connected.Values.Count(v => v);
    public int PortCount => _settings.SerialPorts.Count;

    public bool IsConnected(string portId) =>
        _connected.TryGetValue(portId, out var connected) && connected;

    public bool IsConnecting(string portId) =>
        _connecting.TryGetValue(portId, out var connecting) && connecting;

    public string ConnectionStatusText(string portId)
    {
        if (IsConnected(portId))
            return "已连接";
        if (IsConnecting(portId))
            return "连接中...";

        if (_lastStatus.TryGetValue(portId, out var last)
            && (last.Contains("拒绝", StringComparison.Ordinal)
                || last.Contains("错误", StringComparison.Ordinal)
                || last.Contains("denied", StringComparison.OrdinalIgnoreCase)
                || last.Contains("exist", StringComparison.OrdinalIgnoreCase)))
        {
            return last;
        }

        return "未连接";
    }

    public void ConnectEnabledPorts()
    {
        foreach (var port in _settings.SerialPorts)
        {
            if (port.ConnectionEnabled && !string.IsNullOrEmpty(port.Id))
                ConnectPort(port.Id);
        }

        RaiseSummaryChanged();
    }

    public void ConnectPort(string portId)
    {
        var port = _settings.SerialPortById(portId);
        if (port == null || string.IsNullOrWhiteSpace(port.PortName))
            return;

        if (IsConnected(portId))
        {
            SetPortConnectionEnabled(portId, true);
            return;
        }

        _ = ConnectPortAsync(port);
        SetPortConnectionEnabled(portId, true);
    }

    public void ConnectAll()
    {
        foreach (var port in _settings.SerialPorts)
        {
            if (!string.IsNullOrEmpty(port.Id))
                ConnectPort(port.Id);
        }
    }

    public void DisconnectPort(string portId)
    {
        _connecting[portId] = false;
        if (_ports.TryRemove(portId, out var port))
        {
            try
            {
                if (port.IsOpen)
                    port.Close();
            }
            catch
            {
                // ignore close errors
            }

            port.Dispose();
        }

        SetPortConnected(portId, false);
        SetLastStatus(portId, "已断开连接");
        SetPortConnectionEnabled(portId, false);
    }

    public void DisconnectAll()
    {
        foreach (var port in _settings.SerialPorts)
        {
            if (!string.IsNullOrEmpty(port.Id))
                DisconnectPort(port.Id);
        }

        RaiseSummaryChanged();
    }

    public void SyncPorts()
    {
        var validIds = _settings.SerialPorts.Select(p => p.Id).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
        foreach (var key in _connected.Keys.ToList())
        {
            if (!validIds.Contains(key))
                DisconnectPort(key);
        }

        foreach (var port in _settings.SerialPorts)
        {
            if (port.ConnectionEnabled && !string.IsNullOrEmpty(port.Id))
                ConnectPort(port.Id);
        }

        RaiseSummaryChanged();
    }

    public double MotorCurrentAngle(string portId) => _settings.MotorCurrentAngle(portId);

    public void SetMotorCurrentAngle(string portId, double degrees) =>
        _settings.SetMotorCurrentAngle(portId, degrees);

    public bool SendMotorRelativeMove(string portId, float speedPercent, double frameAngleDegrees, out string? errorMessage)
    {
        if (!IsConnected(portId))
        {
            errorMessage = "串口未连接";
            return false;
        }

        errorMessage = null;
        return true;
    }

    public void SetPortConnectionEnabled(string portId, bool enabled, bool persist = true)
    {
        if (!persist)
            return;

        var ports = _settings.SerialPorts.Select(ClonePort).ToList();
        var changed = false;
        foreach (var port in ports)
        {
            if (port.Id != portId || port.ConnectionEnabled == enabled)
                continue;

            port.ConnectionEnabled = enabled;
            changed = true;
            break;
        }

        if (!changed)
            return;

        _settings.SetSerialPorts(ports);
        _settings.SaveSerialPorts();
    }

    private async Task ConnectPortAsync(SerialPortEntry entry)
    {
        if (string.IsNullOrEmpty(entry.Id))
            return;

        _connecting[entry.Id] = true;
        SetLastStatus(entry.Id, "正在连接...");

        try
        {
            await Task.Run(() =>
            {
                if (_ports.TryRemove(entry.Id, out var existing))
                {
                    try
                    {
                        if (existing.IsOpen)
                            existing.Close();
                    }
                    catch
                    {
                        // ignore
                    }

                    existing.Dispose();
                }

                var port = new SerialPort(entry.PortName, entry.BaudRate, ParseParity(entry.Parity), entry.DataBits, ParseStopBits(entry.StopBits))
                {
                    Handshake = ParseHandshake(entry.FlowControl),
                };
                port.Open();
                _ports[entry.Id] = port;
            }).ConfigureAwait(false);

            SetPortConnected(entry.Id, true);
            SetLastStatus(entry.Id, "已连接");
        }
        catch (Exception ex)
        {
            SetPortConnected(entry.Id, false);
            SetLastStatus(entry.Id, ex.Message);
        }
        finally
        {
            _connecting[entry.Id] = false;
        }
    }

    private void SetPortConnected(string portId, bool connected)
    {
        _connected[portId] = connected;
        PortConnectionChanged?.Invoke(this, new PortConnectionEventArgs { PortId = portId, Connected = connected });
        RaiseSummaryChanged();
    }

    private void SetLastStatus(string portId, string statusText)
    {
        _lastStatus[portId] = statusText;
        PortStatusChanged?.Invoke(this, new PortStatusEventArgs { PortId = portId, StatusText = statusText });
    }

    private void RaiseSummaryChanged() =>
        ConnectionsSummaryChanged?.Invoke(this, new ConnectionsSummaryEventArgs(ConnectedCount, PortCount));

    private static SerialPortEntry ClonePort(SerialPortEntry entry) => new()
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

    private static Parity ParseParity(string value) => value.ToLowerInvariant() switch
    {
        "even" => Parity.Even,
        "odd" => Parity.Odd,
        "mark" => Parity.Mark,
        "space" => Parity.Space,
        _ => Parity.None,
    };

    private static StopBits ParseStopBits(string value) => value switch
    {
        "1.5" => StopBits.OnePointFive,
        "2" => StopBits.Two,
        _ => StopBits.One,
    };

    private static Handshake ParseHandshake(string value) => value.ToLowerInvariant() switch
    {
        "hardware" => Handshake.RequestToSend,
        "software" => Handshake.XOnXOff,
        _ => Handshake.None,
    };
}

public sealed class PortConnectionEventArgs : EventArgs
{
    public required string PortId { get; init; }
    public bool Connected { get; init; }
}

public sealed class PortStatusEventArgs : EventArgs
{
    public required string PortId { get; init; }
    public required string StatusText { get; init; }
}
