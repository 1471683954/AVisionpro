using System.IO.Ports;
using System.Text.RegularExpressions;
using AVisionPro.Core.Utilities;

namespace AVisionPro.Devices.Serial;

public static class SerialHelper
{
    public static ushort Crc16(ReadOnlySpan<byte> buf)
    {
        ushort crc = 0xFFFF;
        foreach (var b in buf)
        {
            crc ^= b;
            for (var j = 0; j < 8; j++)
            {
                if ((crc & 1) != 0)
                    crc = (ushort)((crc >> 1) ^ 0xA001);
                else
                    crc >>= 1;
            }
        }

        return crc;
    }

    public static byte[] HexStringToByteArray(string hexStr)
    {
        var cleaned = Regex.Replace(hexStr, "[^a-fA-F0-9]", string.Empty);
        var bytes = new List<byte>(cleaned.Length / 2);
        for (var i = 0; i + 1 < cleaned.Length; i += 2)
            bytes.Add(Convert.ToByte(cleaned.Substring(i, 2), 16));
        return bytes.ToArray();
    }

    public static byte[] BuildMotorFrame(float speed, double angle)
    {
        var speedPercent = Math.Clamp(speed, 0f, 100f);
        var speedVal = (uint)Math.Round(speedPercent / 100f * AngleConverter.MotorProtocolScale);
        var angleVal = AngleConverter.DegreesToProtocolValue(angle);

        Span<byte> frame = stackalloc byte[16];
        frame[0] = 0x01;
        frame[1] = 0x64;
        frame[2] = 0x01;
        frame[3] = (byte)((speedVal >> 24) & 0xFF);
        frame[4] = (byte)((speedVal >> 16) & 0xFF);
        frame[5] = (byte)((speedVal >> 8) & 0xFF);
        frame[6] = (byte)(speedVal & 0xFF);
        frame[7] = (byte)((angleVal >> 24) & 0xFF);
        frame[8] = (byte)((angleVal >> 16) & 0xFF);
        frame[9] = (byte)((angleVal >> 8) & 0xFF);
        frame[10] = (byte)(angleVal & 0xFF);
        frame[11] = 0x00;
        frame[12] = 0x00;
        frame[13] = 0x00;

        var crc = Crc16(frame[..14]);
        frame[14] = (byte)(crc & 0xFF);
        frame[15] = (byte)((crc >> 8) & 0xFF);

        return frame.ToArray();
    }

    public static string FormatFrameHex(ReadOnlySpan<byte> frame)
    {
        var parts = new string[frame.Length];
        for (var i = 0; i < frame.Length; i++)
            parts[i] = frame[i].ToString("X2");
        return string.Join(' ', parts);
    }

    public static bool SendMotorCommand(string portId, float speed, double angle, out string? errorMessage, out string? frameHex)
    {
        errorMessage = null;
        frameHex = null;

        var frame = BuildMotorFrame(speed, angle);
        frameHex = FormatFrameHex(frame);

        var manager = SerialClientManager.Instance;

        bool TrySend(out string? err)
        {
            var client = manager.ClientForPort(portId);
            if (client == null || !client.IsConnected)
            {
                err = "串口未连接";
                return false;
            }

            return client.SendData(frame, out err);
        }

        if (!manager.IsConnected(portId))
            manager.ConnectPort(portId);

        if (TrySend(out errorMessage))
            return true;

        manager.DisconnectPort(portId);
        manager.ConnectPort(portId);

        if (TrySend(out var retryError))
            return true;

        if (string.IsNullOrEmpty(errorMessage) && !string.IsNullOrEmpty(retryError))
            errorMessage = retryError;
        return false;
    }
}
