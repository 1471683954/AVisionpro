using System.Text.Json.Nodes;
using AVisionPro.Core.Models;

namespace AVisionPro.Devices;

public sealed class VisionConnectResult
{
    public bool Ok { get; init; }
    public string? Error { get; init; }
}

public sealed class VisionSyncResult
{
    public bool Ok { get; init; }
    public string? Error { get; init; }
    public JsonObject Response { get; init; } = new();
}

public sealed class VisionResponseEventArgs : EventArgs
{
    public required string ServerId { get; init; }
    public required JsonObject Response { get; init; }
}

public interface IVisionClientManager
{
    event EventHandler<VisionResponseEventArgs>? ResponseReceived;

    Task<VisionConnectResult> EnsureServerConnectedAsync(string serverId, CancellationToken cancellationToken = default);
    Task<string?> SendCommandAsync(string serverId, string command, JsonObject parameters, CancellationToken cancellationToken = default);
    Task<VisionSyncResult> SendCommandSyncAsync(string serverId, string command, JsonObject parameters, int timeoutMs,
        CancellationToken cancellationToken = default);
    void ClearServerReceiveBuffer(string serverId);
}
