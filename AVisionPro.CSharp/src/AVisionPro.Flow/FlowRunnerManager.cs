using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;

namespace AVisionPro.Flow;

/// <summary>每个流程一个 FlowEngine 实例，Task 驱动（对应 Qt FlowRunnerManager）。</summary>
public sealed class FlowRunnerManager
{
    private static readonly Lazy<FlowRunnerManager> InstanceLazy = new(() => new FlowRunnerManager());
    public static FlowRunnerManager Instance => InstanceLazy.Value;

    private readonly ConcurrentDictionary<string, FlowEngine> _engines = new();
    private readonly IPlcClient _plc;
    private readonly IVisionClientManager _vision;
    private readonly AppSettings _settings;

    public FlowRunnerManager(IPlcClient plc, IVisionClientManager vision, AppSettings? settings = null)
    {
        _plc = plc;
        _vision = vision;
        _settings = settings ?? AppSettings.Instance;
    }

    private FlowRunnerManager()
        : this(new NullPlcClient(), new NullVisionClientManager())
    {
    }

    public event EventHandler<FlowLogEventArgs>? LogMessage;
    public event EventHandler<FlowLifecycleEventArgs>? FlowStarted;
    public event EventHandler<FlowLifecycleEventArgs>? FlowFinished;
    public event EventHandler<FlowNodeStartedEventArgs>? NodeStarted;
    public event EventHandler<FlowNodeFinishedManagerEventArgs>? NodeFinished;
    public event EventHandler<DisplayImageEventArgs>? DisplayImageAt;

    public bool IsFlowRunning(string flowId)
    {
        if (string.IsNullOrEmpty(flowId))
            return false;
        return _engines.TryGetValue(flowId, out var engine) && engine.IsRunning;
    }

    public bool IsAnyRunning() => _engines.Values.Any(e => e.IsRunning);

    public FlowEngine? RunnerForFlow(string flowId)
    {
        _engines.TryGetValue(flowId, out var engine);
        return engine;
    }

    public void RunFlow(string flowId, string? flowName = null)
    {
        if (string.IsNullOrEmpty(flowId))
            return;

        var engine = EnsureRunner(flowId);
        if (engine.IsRunning)
        {
            LogMessage?.Invoke(this, new FlowLogEventArgs
            {
                Message = "流程正在运行，忽略新的触发请求",
                Type = "WARNING",
            });
            return;
        }

        _ = engine.RunFlowAsync(flowId, flowName);
    }

    public void RunFlowFromData(string flowId, string flowName, string dataJson, string? preferredStartNodeId = null)
    {
        if (string.IsNullOrEmpty(flowId))
            return;

        var engine = EnsureRunner(flowId);
        if (engine.IsRunning)
        {
            LogMessage?.Invoke(this, new FlowLogEventArgs
            {
                Message = "流程正在运行，忽略新的运行请求",
                Type = "WARNING",
            });
            return;
        }

        _ = engine.RunFlowFromDataAsync(flowId, flowName, dataJson, preferredStartNodeId);
    }

    public void RunSingleNode(
        string flowId,
        string nodeId,
        FlowNodeType type,
        string title,
        JsonObject config,
        string? flowDataJson = null,
        IReadOnlyDictionary<string, JsonObject>? preservedOutputs = null)
    {
        if (string.IsNullOrEmpty(flowId))
            return;

        var engine = EnsureRunner(flowId);
        if (engine.IsRunning)
        {
            LogMessage?.Invoke(this, new FlowLogEventArgs
            {
                Message = "流程正在运行，忽略单节点运行请求",
                Type = "WARNING",
            });
            return;
        }

        _ = engine.RunSingleNodeAsync(nodeId, type, title, config, flowDataJson, preservedOutputs);
    }

    public void Configure(FlowRunnerServices services)
    {
        foreach (var engine in _engines.Values)
            UnwireRunner(engine);

        _engines.Clear();
        _plcClientOverride = services.Plc;
        _visionOverride = services.Vision;
        if (services.Serial != null)
            _settings.SetSerialBackend(services.Serial);
    }

    private IPlcClient? _plcClientOverride;
    private IVisionClientManager? _visionOverride;

    private FlowEngine EnsureRunner(string flowId)
    {
        return _engines.GetOrAdd(flowId, id =>
        {
            var plc = _plcClientOverride ?? _plc;
            var vision = _visionOverride ?? _vision;
            var engine = new FlowEngine(plc, vision, _settings);
            WireRunner(engine, id);
            return engine;
        });
    }

    private void WireRunner(FlowEngine runner, string flowId)
    {
        runner.LogMessage += (_, e) => LogMessage?.Invoke(this, e);
        runner.FlowStarted += (_, e) =>
        {
            var id = string.IsNullOrEmpty(e.FlowId) ? flowId : e.FlowId;
            FlowStarted?.Invoke(this, new FlowLifecycleEventArgs { FlowId = id, FlowName = e.FlowName });
        };
        runner.FlowFinished += (_, e) =>
        {
            var id = string.IsNullOrEmpty(e.FlowId) ? flowId : e.FlowId;
            FlowFinished?.Invoke(this, new FlowLifecycleEventArgs { FlowId = id, FlowName = e.FlowName, Success = e.Success });
        };
        runner.NodeStarted += (_, e) =>
            NodeStarted?.Invoke(this, new FlowNodeStartedEventArgs { FlowId = flowId, NodeId = e.NodeId, NodeTitle = e.NodeTitle });
        runner.NodeFinished += (_, e) =>
            NodeFinished?.Invoke(this, new FlowNodeFinishedManagerEventArgs
            {
                FlowId = flowId,
                NodeId = e.NodeId,
                Success = e.Success,
                DurationMs = e.DurationMs,
            });
        runner.DisplayImageAt += (_, e) => DisplayImageAt?.Invoke(this, e);
    }

    private static void UnwireRunner(FlowEngine runner)
    {
        // engines are discarded on reconfigure; no persistent unsubscribe needed for singleton manager
    }

    private sealed class NullPlcClient : IPlcClient
    {
        public bool IsConnected => false;
        public bool ReadVariable(PlcVariableEntry entry, out string value, out string? errorMessage)
        {
            value = string.Empty;
            errorMessage = "PLC 客户端未配置";
            return false;
        }

        public bool WriteVariable(PlcVariableEntry entry, string value, out string? errorMessage)
        {
            errorMessage = "PLC 客户端未配置";
            return false;
        }
    }

    private sealed class NullVisionClientManager : IVisionClientManager
    {
        public event EventHandler<VisionResponseEventArgs>? ResponseReceived;

        public Task<VisionConnectResult> EnsureServerConnectedAsync(string serverId, CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisionConnectResult { Ok = false, Error = "视觉客户端未配置" });

        public Task<string?> SendCommandAsync(string serverId, string command, JsonObject parameters, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);

        public Task<VisionSyncResult> SendCommandSyncAsync(string serverId, string command, JsonObject parameters, int timeoutMs,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new VisionSyncResult { Ok = false, Error = "视觉客户端未配置" });

        public void ClearServerReceiveBuffer(string serverId)
        {
        }
    }
}

public sealed class FlowRunnerServices
{
    public required IPlcClient Plc { get; init; }
    public required IVisionClientManager Vision { get; init; }
    public ISerialService? Serial { get; init; }
}

public sealed class FlowNodeStartedEventArgs : EventArgs
{
    public required string FlowId { get; init; }
    public required string NodeId { get; init; }
    public required string NodeTitle { get; init; }
}

public sealed class FlowNodeFinishedManagerEventArgs : EventArgs
{
    public required string FlowId { get; init; }
    public required string NodeId { get; init; }
    public bool Success { get; init; }
    public long DurationMs { get; init; }
}
