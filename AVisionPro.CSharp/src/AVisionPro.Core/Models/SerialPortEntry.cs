namespace AVisionPro.Core.Models;

public sealed class SerialPortEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PortName { get; set; } = "ttyUSB0";
    public int BaudRate { get; set; } = 9600;
    public int DataBits { get; set; } = 8;
    public string Parity { get; set; } = "none";
    public string StopBits { get; set; } = "1";
    public string FlowControl { get; set; } = "none";
    public bool ConnectionEnabled { get; set; }
    public double CurrentAngle { get; set; }

    public string DisplayText => $"{Name} ({PortName} @ {BaudRate})";
}
