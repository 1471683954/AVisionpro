namespace AVisionPro.Core.Models;

public sealed class VisionServerEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = "127.0.0.1";
    public ushort Port { get; set; } = 8888;
    public bool AutoReconnect { get; set; } = true;
    public bool ConnectionEnabled { get; set; }

    public string AddressText => $"{Host}:{Port}";

    public string DisplayText => $"{Name} ({AddressText})";
}
