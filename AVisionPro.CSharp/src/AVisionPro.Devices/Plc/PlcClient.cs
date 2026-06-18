using System.Buffers.Binary;
using System.Text;
using AVisionPro.Core.Models;

namespace AVisionPro.Devices.Plc;

public sealed class PlcClient : IPlcClient
{
    private static readonly Lazy<PlcClient> InstanceLazy = new(() => new PlcClient());
    public static PlcClient Instance => InstanceLazy.Value;

    private readonly object _ioLock = new();
    private IntPtr _client = IntPtr.Zero;
    private bool _connected;
    private string _connectedIp = string.Empty;

    private PlcClient()
    {
        if (Snap7Native.Availability.IsAvailable)
            _client = Snap7Native.Cli_Create();
    }

    public bool IsConnected
    {
        get
        {
            lock (_ioLock)
                return _connected;
        }
    }

    public string ConnectedIp
    {
        get
        {
            lock (_ioLock)
                return _connectedIp;
        }
    }

    public bool ConnectToPlc(string ip, int rack, int slot, out string? errorMessage)
    {
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(ip))
        {
            errorMessage = "PLC IP 地址不能为空";
            return false;
        }

        if (!Snap7Native.Availability.IsAvailable)
        {
            errorMessage = Snap7Native.Availability.ErrorMessage ?? "snap7 原生库不可用";
            return false;
        }

        lock (_ioLock)
        {
            if (_client == IntPtr.Zero)
                _client = Snap7Native.Cli_Create();

            if (_connected)
                DisconnectFromPlcInternal();

            var ret = Snap7Native.Cli_ConnectTo(_client, ip.Trim(), rack, slot);
            if (ret != 0)
            {
                errorMessage = $"PLC 连接失败，错误码: {ret}";
                return false;
            }

            _connected = true;
            _connectedIp = ip.Trim();
            return true;
        }
    }

    public void DisconnectFromPlc()
    {
        lock (_ioLock)
            DisconnectFromPlcInternal();
    }

    public bool ReadVariable(PlcVariableEntry entry, out string value, out string? errorMessage)
    {
        value = string.Empty;
        errorMessage = null;

        lock (_ioLock)
        {
            if (!_connected || _client == IntPtr.Zero)
            {
                errorMessage = "PLC 未连接";
                return false;
            }

            var size = Math.Max(1, entry.ByteSize);
            var buffer = new byte[size];
            var ret = Snap7Native.Cli_DBRead(_client, entry.DbNumber, entry.Offset, size, buffer);
            if (ret != 0)
            {
                errorMessage = $"读取失败，错误码: {ret}";
                return false;
            }

            value = entry.DataType switch
            {
                PlcDataType.Int32 => ReadInt32Be(buffer).ToString(),
                PlcDataType.Float => ReadFloatBe(buffer).ToString("F3"),
                PlcDataType.Bool => buffer[0] != 0 ? "true" : "false",
                PlcDataType.String => ReadS7String(buffer),
                _ => ReadInt16Be(buffer).ToString(),
            };
            return true;
        }
    }

    public bool WriteVariable(PlcVariableEntry entry, string value, out string? errorMessage)
    {
        errorMessage = null;

        lock (_ioLock)
        {
            if (!_connected || _client == IntPtr.Zero)
            {
                errorMessage = "PLC 未连接";
                return false;
            }

            var size = Math.Max(1, entry.ByteSize);
            var buffer = new byte[size];

            switch (entry.DataType)
            {
                case PlcDataType.Int32:
                    WriteInt32Be(buffer, int.TryParse(value, out var i32) ? i32 : 0);
                    break;
                case PlcDataType.Float:
                    WriteFloatBe(buffer, float.TryParse(value, out var f) ? f : 0f);
                    break;
                case PlcDataType.Bool:
                {
                    var trimmed = value.Trim().ToLowerInvariant();
                    buffer[0] = trimmed is "1" or "true" or "on" or "yes" ? (byte)1 : (byte)0;
                    break;
                }
                case PlcDataType.String:
                    WriteS7String(buffer, value);
                    break;
                default:
                    WriteInt16Be(buffer, short.TryParse(value, out var i16) ? i16 : (short)0);
                    break;
            }

            var ret = Snap7Native.Cli_DBWrite(_client, entry.DbNumber, entry.Offset, size, buffer);
            if (ret != 0)
            {
                errorMessage = $"写入失败，错误码: {ret}";
                return false;
            }

            return true;
        }
    }

    private void DisconnectFromPlcInternal()
    {
        if (_client == IntPtr.Zero)
            return;

        if (_connected)
        {
            Snap7Native.Cli_Disconnect(_client);
            _connected = false;
            _connectedIp = string.Empty;
        }
    }

    private static short ReadInt16Be(ReadOnlySpan<byte> data)
    {
        if (data.Length <= 0)
            return 0;
        if (data.Length < sizeof(short))
            return data[0];
        return BinaryPrimitives.ReadInt16BigEndian(data);
    }

    private static int ReadInt32Be(ReadOnlySpan<byte> data)
    {
        if (data.Length <= 0)
            return 0;
        if (data.Length < sizeof(int))
            return ReadInt16Be(data);
        return BinaryPrimitives.ReadInt32BigEndian(data);
    }

    private static float ReadFloatBe(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(float))
            return 0f;
        return BinaryPrimitives.ReadSingleBigEndian(data);
    }

    private static void WriteInt16Be(Span<byte> data, short val)
    {
        if (data.Length >= sizeof(short))
            BinaryPrimitives.WriteInt16BigEndian(data, val);
        else if (data.Length == 1)
            data[0] = (byte)(val & 0xFF);
    }

    private static void WriteInt32Be(Span<byte> data, int val)
    {
        if (data.Length >= sizeof(int))
            BinaryPrimitives.WriteInt32BigEndian(data, val);
        else if (data.Length >= sizeof(short))
            WriteInt16Be(data, (short)val);
        else if (data.Length == 1)
            data[0] = (byte)(val & 0xFF);
    }

    private static void WriteFloatBe(Span<byte> data, float val)
    {
        if (data.Length >= sizeof(float))
            BinaryPrimitives.WriteSingleBigEndian(data, val);
    }

    private static string ReadS7String(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 2)
        {
            var maxLen = Math.Max(0, data.Length - 2);
            var curLen = Math.Min(data[1], maxLen);
            if (curLen > 0)
                return Encoding.UTF8.GetString(data.Slice(2, curLen));
            return string.Empty;
        }

        var nullPos = data.IndexOf((byte)0);
        var text = nullPos >= 0 ? data[..nullPos] : data;
        return Encoding.UTF8.GetString(text);
    }

    private static void WriteS7String(Span<byte> data, string value)
    {
        if (data.Length <= 0)
            return;

        var raw = Encoding.UTF8.GetBytes(value);
        if (data.Length >= 2)
        {
            var maxLen = data.Length - 2;
            var curLen = Math.Min(raw.Length, maxLen);
            data[0] = (byte)maxLen;
            data[1] = (byte)curLen;
            if (curLen > 0)
                raw.AsSpan(0, curLen).CopyTo(data[2..]);
            return;
        }

        var copyLen = Math.Min(raw.Length, data.Length);
        if (copyLen > 0)
            raw.AsSpan(0, copyLen).CopyTo(data);
    }
}
