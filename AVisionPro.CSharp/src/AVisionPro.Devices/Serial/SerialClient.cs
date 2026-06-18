using System.IO.Ports;

namespace AVisionPro.Devices.Serial;

public sealed class SerialClient : IDisposable
{
    private readonly SerialPort _port;
    private readonly object _bufferLock = new();
    private byte[] _receiveBuffer = [];

    public SerialClient()
    {
        _port = new SerialPort();
        _port.DataReceived += OnDataReceived;
    }

    public event EventHandler<bool>? ConnectionChanged;
    public event EventHandler<byte[]>? DataReceived;

    public string PortId { get; set; } = string.Empty;

    public bool IsConnected => _port.IsOpen;

    public string PortName => _port.PortName;

    public bool OpenPort(string portName, int baudRate, int dataBits, string parity, string stopBits, string flowControl,
        out string? errorMessage)
    {
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(portName))
        {
            errorMessage = "请选择串口";
            return false;
        }

        if (_port.IsOpen)
            ClosePort();

        _port.PortName = portName;
        _port.BaudRate = baudRate;
        _port.DataBits = ParseDataBits(dataBits);
        _port.Parity = ParseParity(parity);
        _port.StopBits = ParseStopBits(stopBits);
        _port.Handshake = ParseFlowControl(flowControl);

        try
        {
            _port.Open();
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }

        lock (_bufferLock)
            _receiveBuffer = [];

        ConnectionChanged?.Invoke(this, true);
        return true;
    }

    public void ClosePort()
    {
        if (!_port.IsOpen)
            return;

        try
        {
            _port.Close();
        }
        catch
        {
        }

        lock (_bufferLock)
            _receiveBuffer = [];

        ConnectionChanged?.Invoke(this, false);
    }

    public bool SendData(ReadOnlySpan<byte> data, out string? errorMessage)
    {
        errorMessage = null;

        if (!_port.IsOpen)
        {
            errorMessage = "串口未打开";
            return false;
        }

        if (data.IsEmpty)
            return true;

        try
        {
            _port.DiscardOutBuffer();
            _port.Write(data.ToArray(), 0, data.Length);

            _port.BaseStream.Flush();
            Thread.Sleep(10);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            ClosePort();
            return false;
        }

        return true;
    }

    public byte[] TakeReceivedBuffer()
    {
        lock (_bufferLock)
        {
            var data = _receiveBuffer;
            _receiveBuffer = [];
            return data;
        }
    }

    public void Dispose()
    {
        ClosePort();
        _port.DataReceived -= OnDataReceived;
        _port.Dispose();
    }

    private void OnDataReceived(object? sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            if (!_port.IsOpen)
                return;

            var bytesToRead = _port.BytesToRead;
            if (bytesToRead <= 0)
                return;

            var chunk = new byte[bytesToRead];
            var read = _port.Read(chunk, 0, chunk.Length);
            if (read <= 0)
                return;

            var actual = chunk.AsSpan(0, read).ToArray();
            lock (_bufferLock)
            {
                var combined = new byte[_receiveBuffer.Length + actual.Length];
                _receiveBuffer.CopyTo(combined, 0);
                actual.CopyTo(combined, _receiveBuffer.Length);
                _receiveBuffer = combined;
            }

            DataReceived?.Invoke(this, actual);
        }
        catch
        {
        }
    }

    private static Parity ParseParity(string value) => value.Trim().ToLowerInvariant() switch
    {
        "even" => Parity.Even,
        "odd" => Parity.Odd,
        "space" => Parity.Space,
        "mark" => Parity.Mark,
        _ => Parity.None,
    };

    private static StopBits ParseStopBits(string value) => value.Trim().ToLowerInvariant() switch
    {
        "1.5" or "1_5" => StopBits.OnePointFive,
        "2" => StopBits.Two,
        _ => StopBits.One,
    };

    private static Handshake ParseFlowControl(string value) => value.Trim().ToLowerInvariant() switch
    {
        "hardware" => Handshake.RequestToSend,
        "software" => Handshake.XOnXOff,
        _ => Handshake.None,
    };

    private static int ParseDataBits(int bits) => bits switch
    {
        5 => 5,
        6 => 6,
        7 => 7,
        _ => 8,
    };
}
