using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Core.Utilities;
using AVisionPro.Devices;
using AVisionPro.Scripting;

namespace AVisionPro.Flow;

public sealed class FlowLogEventArgs : EventArgs
{
    public required string Message { get; init; }
    public required string Type { get; init; }
}

public sealed class FlowNodeEventArgs : EventArgs
{
    public required string NodeId { get; init; }
    public required string NodeTitle { get; init; }
}

public sealed class FlowNodeFinishedEventArgs : EventArgs
{
    public required string NodeId { get; init; }
    public bool Success { get; init; }
    public long DurationMs { get; init; }
}

public sealed class FlowLifecycleEventArgs : EventArgs
{
    public required string FlowId { get; init; }
    public string FlowName { get; init; } = string.Empty;
    public bool Success { get; init; }
}

public sealed class DisplayImageEventArgs : EventArgs
{
    public int WindowIndex { get; init; }
    public byte[] Data { get; init; } = [];
    public string VarName { get; init; } = string.Empty;
    public bool ShowResult { get; init; }
    public bool IsOk { get; init; }
}

/// <summary>异步流程执行引擎（对应 Qt FlowRunner）。</summary>
public sealed class FlowEngine
{
    private const int VisionResponseTimeoutMs = 15000;
    private const int VisionMatResponseTimeoutMs = 60000;
    private const int VisionProcessCompleteTimeoutMs = 120000;
    private const int MaxFlowSteps = 1000;

    private readonly IPlcClient _plc;
    private readonly IVisionClientManager _vision;
    private readonly AppSettings _settings;
    private readonly object _sync = new();

    private Dictionary<string, RuntimeFlowNode> _nodes = new();
    private Dictionary<string, List<string>> _predecessors = new();
    private Dictionary<string, object?> _context = new();
    private Dictionary<string, byte[]> _matCache = new();
    private Dictionary<string, string> _matVarCache = new();
    private Dictionary<string, long> _nodeStartMs = new();
    private Stack<SavedFlowState> _savedFlows = new();

    private bool _running;
    private bool _singleNodeMode;
    private bool _awaitingVisionProcessComplete;
    private string _singleNodeTitle = string.Empty;
    private WaitKind _waitKind = WaitKind.None;
    private int _pendingWindowIndex;
    private string _pendingRequestId = string.Empty;
    private string _pendingSavePath = string.Empty;
    private int _nodeStepCount;
    private string _flowId = string.Empty;
    private string _flowName = string.Empty;
    private string _currentNodeId = string.Empty;
    private string? _activeServerId;
    private CancellationTokenSource? _runCts;
    private TaskCompletionSource<JsonObject>? _responseTcs;
    private TaskCompletionSource<JsonObject>? _statusUpdateTcs;

    private Dictionary<string, int> _requiredPredCount = new();
    private Dictionary<string, int> _completedPredCount = new();
    private Queue<string> _readyQueue = new();
    private HashSet<string> _scheduledOrFinished = new();
    private HashSet<string> _activeNodeIds = new();
    private Dictionary<string, string> _branchTakenTargetByNode = new();

    public FlowEngine(IPlcClient plc, IVisionClientManager vision, AppSettings? settings = null)
    {
        _plc = plc;
        _vision = vision;
        _settings = settings ?? AppSettings.Instance;
        _vision.ResponseReceived += OnVisionResponse;
    }

    public bool IsRunning
    {
        get { lock (_sync) return _running; }
    }

    public bool IsSingleNodeMode
    {
        get { lock (_sync) return _singleNodeMode; }
    }

    public string RunningFlowId
    {
        get { lock (_sync) return _flowId; }
    }

    public event EventHandler<FlowLogEventArgs>? LogMessage;
    public event EventHandler<FlowLifecycleEventArgs>? FlowStarted;
    public event EventHandler<FlowLifecycleEventArgs>? FlowFinished;
    public event EventHandler<FlowNodeEventArgs>? NodeStarted;
    public event EventHandler<FlowNodeFinishedEventArgs>? NodeFinished;
    public event EventHandler<DisplayImageEventArgs>? DisplayImageAt;

    public object? ContextValue(string key)
    {
        lock (_sync)
            return _context.GetValueOrDefault(key);
    }

    public JsonObject NodeOutputs(string nodeId)
    {
        lock (_sync)
            return _context.GetValueOrDefault($"nodeOut_{nodeId}") as JsonObject ?? new JsonObject();
    }

    public JsonObject NodeInputs(string nodeId)
    {
        lock (_sync)
            return _context.GetValueOrDefault($"nodeIn_{nodeId}") as JsonObject ?? new JsonObject();
    }

    public string NodeOutputString(string nodeId, string key = "value")
    {
        lock (_sync)
        {
            var outputs = NodeOutputs(nodeId);
            if (outputs[key] != null)
                return outputs[key]!.ToString();
            if (key == "value" && _context.TryGetValue($"out_{nodeId}", out var legacy))
                return legacy?.ToString() ?? string.Empty;
            return string.Empty;
        }
    }

    public Task RunFlowAsync(string flowId, string? flowName = null, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_running)
            {
                EmitLog("流程正在运行，忽略新的触发请求", "WARNING");
                return Task.CompletedTask;
            }
        }

        _flowId = flowId;
        _flowName = string.IsNullOrEmpty(flowName) ? FlowStore.FlowNameById(flowId) ?? flowId : flowName;
        ResetAsyncWaitState();
        ClearFlowSession();
        _singleNodeMode = false;
        _singleNodeTitle = string.Empty;

        var json = FlowStore.LoadFlowDataJson(flowId);
        if (string.IsNullOrEmpty(json))
        {
            EmitLog($"流程加载失败: {_flowName}", "ERROR");
            return Task.CompletedTask;
        }

        if (!LoadFlowGraphFromData(json))
        {
            EmitLog($"流程加载失败: {_flowName}", "ERROR");
            return Task.CompletedTask;
        }

        return StartLoadedFlowAsync(null, cancellationToken);
    }

    public Task RunFlowFromDataAsync(
        string flowId,
        string flowName,
        string dataJson,
        string? preferredStartNodeId = null,
        CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_running)
            {
                EmitLog("流程正在运行，忽略新的运行请求", "WARNING");
                return Task.CompletedTask;
            }
        }

        _flowId = flowId;
        _flowName = flowName;
        ResetAsyncWaitState();
        ClearFlowSession();
        _singleNodeMode = false;
        _singleNodeTitle = string.Empty;

        if (!LoadFlowGraphFromData(dataJson))
        {
            EmitLog($"流程加载失败: {_flowName}", "ERROR");
            return Task.CompletedTask;
        }

        return StartLoadedFlowAsync(preferredStartNodeId, cancellationToken);
    }

    public Task RunSingleNodeAsync(
        string nodeId,
        FlowNodeType type,
        string title,
        JsonObject config,
        string? flowDataJson = null,
        IReadOnlyDictionary<string, JsonObject>? preservedOutputs = null,
        CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (_running)
            {
                EmitLog("流程正在运行，忽略单节点运行请求", "WARNING");
                return Task.CompletedTask;
            }
        }

        ResetAsyncWaitState();
        _flowId = string.Empty;
        _flowName = "单节点调试";
        _context.Clear();
        RestorePreservedOutputs(preservedOutputs);
        _singleNodeMode = true;

        if (!string.IsNullOrEmpty(flowDataJson))
        {
            if (!LoadFlowGraphFromData(flowDataJson))
            {
                _singleNodeMode = false;
                _context.Clear();
                RestorePreservedOutputs(preservedOutputs);
                EmitLog("单节点运行失败: 流程数据无效", "ERROR");
                return Task.CompletedTask;
            }
        }
        else
        {
            _nodes.Clear();
            _predecessors.Clear();
        }

        if (!_nodes.ContainsKey(nodeId))
        {
            _nodes[nodeId] = new RuntimeFlowNode { Id = nodeId, Type = type };
        }

        var node = _nodes[nodeId];
        node.Type = type;
        node.Title = string.IsNullOrEmpty(title) ? FlowNodeTypeNames.GetName(type) : title;
        node.Config = config;
        _singleNodeTitle = node.Title;

        _running = true;
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingRequestId = string.Empty;
        _nodeStepCount = 0;
        _currentNodeId = nodeId;

        EmitFlowStarted(_flowId, _flowName);
        EmitLog($"单节点运行: {node.Title}", "INFO");
        return RunCurrentNodeAsync(cancellationToken);
    }

    private bool LoadFlowGraphFromData(string json)
    {
        var built = FlowGraphBuilder.BuildFromJson(json);
        _nodes = built.Nodes;
        _predecessors = built.Predecessors;
        if (built.HasCycle)
        {
            EmitLog("流程图存在环路，无法运行", "ERROR");
            return false;
        }

        return built.Nodes.Count > 0;
    }

    private Task StartLoadedFlowAsync(string? preferredStartNodeId, CancellationToken cancellationToken)
    {
        ResetDagScheduler();

        HashSet<string>? scope = null;
        if (!string.IsNullOrEmpty(preferredStartNodeId))
        {
            if (!_nodes.ContainsKey(preferredStartNodeId))
            {
                EmitLog($"流程「{_flowName}」无法定位选中模块", "ERROR");
                return Task.CompletedTask;
            }

            scope = CollectSubgraphNodeIds(preferredStartNodeId);
            if (scope.Count == 0)
            {
                EmitLog($"流程「{_flowName}」无法定位选中模块所在子图", "ERROR");
                return Task.CompletedTask;
            }
        }

        if (!InitDagScheduler(scope))
        {
            EmitLog($"流程「{_flowName}」调度初始化失败", "ERROR");
            return Task.CompletedTask;
        }

        if (_readyQueue.Count == 0)
        {
            EmitLog($"流程「{_flowName}」没有可运行的启用模块", "ERROR");
            return Task.CompletedTask;
        }

        _running = true;
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingRequestId = string.Empty;
        _nodeStepCount = 0;
        _currentNodeId = string.Empty;

        EmitFlowStarted(_flowId, _flowName);
        var entryTitles = _readyQueue
            .Select(id => _nodes.GetValueOrDefault(id)?.Title ?? id)
            .ToList();
        EmitLog(
            entryTitles.Count == 1
                ? $"开始运行流程「{_flowName}」，入口: {entryTitles[0]}"
                : $"开始运行流程「{_flowName}」，入口: {string.Join("、", entryTitles)}",
            "INFO");
        return TryRunNextReadyNodeAsync(cancellationToken);
    }

    private async Task RunCurrentNodeAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (!_running || string.IsNullOrEmpty(_currentNodeId) || _waitKind != WaitKind.None)
                return;
        }

        if (!_nodes.TryGetValue(_currentNodeId, out var node))
        {
            await FinishFlowAsync(false, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!IsNodeEnabled(node) && !_singleNodeMode)
        {
            await SkipDisabledNodeAsync(node, cancellationToken).ConfigureAwait(false);
            return;
        }

        EmitNodeStarted(node.Id, node.Title);
        _nodeStartMs[node.Id] = Stopwatch.GetTimestamp();
        SetNodeInputs(node.Id, CollectRunnerNodeInputs(node));
        EmitLog($"运行节点: {node.Title}", "INFO");

        var config = node.Config as JsonObject ?? new JsonObject();
        await ExecuteNodeAsync(node, config, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> ExecuteNodeAsync(RuntimeFlowNode node, JsonObject config, CancellationToken cancellationToken)
    {
        switch (node.Type)
        {
            case FlowNodeType.ReadPlc:
                return await ExecuteReadPlcAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.WritePlc:
                return await ExecuteWritePlcAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.ReadImage:
                return await ExecuteReadImageAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.VisionProcess:
                return await ExecuteVisionProcessAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.Delay:
                return await ExecuteDelayAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.Branch:
                return await ExecuteBranchAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.DisplayView:
                return await ExecuteDisplayViewAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.ReadVisionVar:
                return await ExecuteReadVisionVarAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.WriteVisionVar:
                return await ExecuteWriteVisionVarAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.ConvertAngle:
                return await ExecuteConvertAngleAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.HomeAngle:
                return await ExecuteHomeAngleAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.SaveImage:
                return await ExecuteSaveImageAsync(node, config, cancellationToken).ConfigureAwait(false);
            case FlowNodeType.CSharpScript:
                return await ExecuteCSharpScriptAsync(node, config, cancellationToken).ConfigureAwait(false);
            default:
                await CompleteNodeAsync(true, cancellationToken).ConfigureAwait(false);
                return true;
        }
    }

    private async Task<bool> ExecuteReadPlcAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var variableIds = FlowReadPlcConfig.GetReadVariableIds(config);
        if (variableIds.Count == 0)
        {
            EmitLog("读 PLC 失败: 未配置变量", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        string? firstValue = null;
        foreach (var variableId in variableIds)
        {
            var entry = _settings.FindPlcVariable(variableId);
            if (entry == null)
            {
                EmitLog($"读 PLC 失败: 变量 {variableId} 不存在", "ERROR");
                await CompleteNodeAsync(false, ct).ConfigureAwait(false);
                return false;
            }

            if (!_plc.ReadVariable(entry, out var value, out var errorMessage))
            {
                EmitLog($"读 PLC 失败 ({entry.Name}): {errorMessage}", "ERROR");
                await CompleteNodeAsync(false, ct).ConfigureAwait(false);
                return false;
            }

            value = FlowReadPlcConfig.NormalizeReadValue(entry, value);
            _context[$"plc_{entry.Id}"] = value;
            firstValue ??= value;
            EmitLog($"读 PLC {entry.Name} = {value}", "SUCCESS");
        }

        if (firstValue != null)
            _context["lastPlcValue"] = firstValue;

        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return !_singleNodeMode || _running;
    }

    private async Task<bool> ExecuteWritePlcAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var variableId = config["variableId"]?.ToString() ?? string.Empty;
        var writeValue = FlowNodeInputBinding.ResolveInputBindingValue(
            config, "value", FlowPortValueType.String, node.Id, _nodes, _predecessors, _context,
            out var valueOk, out var valueError);

        var entry = _settings.FindPlcVariable(variableId);
        if (entry == null)
        {
            EmitLog("写 PLC 失败: 未配置变量", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!valueOk)
        {
            EmitLog($"写 PLC 失败: {valueError}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!_plc.WriteVariable(entry, writeValue, out var errorMessage))
        {
            EmitLog($"写 PLC 失败: {errorMessage}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        _context["lastPlcWriteValue"] = writeValue;
        EmitLog($"写 PLC {entry.Name} = {writeValue}", "SUCCESS");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteReadImageAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var server = ResolveVisionServer(config["serverId"]?.ToString());
        if (server == null)
        {
            EmitLog("读图像失败: 未配置视觉服务器", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var varName = config["varName"]?.ToString() ?? "image";
        var parameters = new JsonObject { ["var_name"] = varName };
        var timeout = VisionReadTimeoutMs(node, WaitKind.VisionRead);
        if (!await SendVisionCommandAsync(WaitKind.VisionRead, "read_var", parameters, timeout, ct).ConfigureAwait(false))
        {
            EmitLog("读图像失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteVisionProcessAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var server = ResolveVisionServer(config["serverId"]?.ToString());
        if (server == null)
        {
            EmitLog("视觉处理失败: 请选择视觉服务器", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await SendVisionCommandAsync(WaitKind.VisionProcess, "run_once", new JsonObject(), VisionResponseTimeoutMs, ct).ConfigureAwait(false))
        {
            EmitLog("视觉处理失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        EmitLog($"视觉处理: 向 {server.DisplayText} 发送单次运行", "INFO");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteDelayAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var delayText = FlowNodeInputBinding.ResolveInputBindingValue(
            config, "delayMs", FlowPortValueType.Int, node.Id, _nodes, _predecessors, _context,
            out var delayOk, out var delayError);

        if (!delayOk)
        {
            EmitLog($"延时失败: {delayError}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!int.TryParse(delayText, out var delayMs))
            delayMs = 0;

        _waitKind = WaitKind.Delay;
        try
        {
            await Task.Delay(Math.Max(0, delayMs), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _waitKind = WaitKind.None;
            throw;
        }

        _waitKind = WaitKind.None;
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteCSharpScriptAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        FlowScriptConfig.EnsureDefaults(config);
        var dllPath = FlowScriptConfig.ResolveDllFullPath(config);
        if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
        {
            EmitLog("C# 脚本失败: 未编译或 DLL 缺失，请在节点设置中点击「编译」", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var inputs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var input in FlowScriptConfig.GetInputs(config))
        {
            var portType = FlowNodeInputBinding.FlowPortValueTypeFromScript(input.ValueType);
            var value = FlowNodeInputBinding.ResolveInputBindingValue(
                config, input.Key, portType, node.Id, _nodes, _predecessors, _context,
                out var inputOk, out var inputError);
            if (!inputOk)
            {
                EmitLog($"C# 脚本失败 ({input.Name}): {inputError}", "ERROR");
                await CompleteNodeAsync(false, ct).ConfigureAwait(false);
                return false;
            }

            inputs[input.Name] = value;
        }

        var result = FlowScriptHost.Run(dllPath, FlowScriptConfig.GetScriptClassName(config), inputs);
        if (!result.Success)
        {
            EmitLog($"C# 脚本运行失败: {result.ErrorMessage}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (result.Outputs != null)
        {
            foreach (var (sourceKey, value) in result.Outputs)
                _context[sourceKey] = value;
        }

        EmitLog("C# 脚本执行完成", "SUCCESS");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return !_singleNodeMode || _running;
    }

    private async Task<bool> ExecuteBranchAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        if (!_singleNodeMode)
            PrepareBranchInputs(node);

        var match = ResolveBranchMatch(node);

        if (_singleNodeMode)
        {
            if (!match.Matched)
                EmitLog("单节点调试: 无满足的分支条件", "WARNING");
            else if (string.IsNullOrEmpty(match.TargetId))
                EmitLog($"单节点调试: 分支「{match.BranchName}」命中，但连线 {match.BranchIndex + 1} 未连接子节点", "WARNING");
            else
            {
                var targetTitle = _nodes.GetValueOrDefault(match.TargetId)?.Title ?? match.TargetId;
                EmitLog($"单节点调试: 分支「{match.BranchName}」命中 → 连线 {match.BranchIndex + 1}「{targetTitle}」", "INFO");
            }

            if (match.Matched)
            {
                SetNodeOutputs(node.Id, new JsonObject
                {
                    ["value"] = (match.BranchIndex + 1).ToString(),
                    ["branchIndex"] = match.BranchIndex,
                    ["branchName"] = match.BranchName,
                });
            }

            await CompleteNodeAsync(true, ct).ConfigureAwait(false);
            return false;
        }

        var matches = ResolveAllBranchMatches(node);
        if (matches.Count == 0)
        {
            var lastVision = _context.GetValueOrDefault("lastVisionVarValue")?.ToString();
            var lastPlc = _context.GetValueOrDefault("lastPlcValue")?.ToString();
            var recent = string.IsNullOrEmpty(lastVision) ? lastPlc : lastVision;
            EmitLog($"分支: 无满足条件（最近输入值: {recent}）", "WARNING");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var primary = matches[0];
        SetNodeOutputs(node.Id, new JsonObject
        {
            ["value"] = (primary.BranchIndex + 1).ToString(),
            ["branchIndex"] = primary.BranchIndex,
            ["branchName"] = primary.BranchName,
        });

        var hasRunnablePath = false;
        var mainMatch = matches.FirstOrDefault(item => item.BranchIndex == 0 && !string.IsNullOrEmpty(item.TargetId));
        if (mainMatch != null)
        {
            hasRunnablePath = true;
            var targetTitle = _nodes.GetValueOrDefault(mainMatch.TargetId)?.Title ?? mainMatch.TargetId;
            EmitLog($"分支: 第一分支「{mainMatch.BranchName}」→ {targetTitle}（当前线程）", "SUCCESS");
            _branchTakenTargetByNode[node.Id] = mainMatch.TargetId;
        }

        foreach (var branchMatch in matches.Where(item => item.BranchIndex >= 1))
        {
            if (string.IsNullOrEmpty(branchMatch.TargetId))
            {
                EmitLog($"分支: 第 {branchMatch.BranchIndex + 1} 行「{branchMatch.BranchName}」命中，但连线未连接", "WARNING");
                continue;
            }

            hasRunnablePath = true;
            StartBranchSubgraphOnThread(branchMatch, ct);
        }

        if (!hasRunnablePath)
        {
            EmitLog("分支: 条件已命中，但没有可运行的下游连线", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteDisplayViewAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        _pendingWindowIndex = config["windowIndex"]?.GetValue<int>() ?? 0;
        var sourceNodeId = ResolveMatSourceNodeId(node);
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            EmitLog("显示界面失败: 未选择 mat 来源", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var sourceNode = _nodes.GetValueOrDefault(sourceNodeId);
        var sourceTitle = string.IsNullOrEmpty(sourceNode?.Title) ? sourceNodeId[..Math.Min(8, sourceNodeId.Length)] : sourceNode.Title;
        var imageData = CachedMatImage(sourceNodeId);

        if (imageData.Length > 0)
        {
            var varName = _matVarCache.GetValueOrDefault(sourceNodeId)
                          ?? _context.GetValueOrDefault($"matVar_{sourceNodeId}")?.ToString()
                          ?? string.Empty;
            _context[$"displayValue_{node.Id}"] = string.IsNullOrEmpty(varName) ? "mat" : varName;
            EmitDisplayViewImage(_pendingWindowIndex, imageData, varName, node);
            EmitLog($"显示界面: 窗口 {_pendingWindowIndex + 1} 显示 {(string.IsNullOrEmpty(varName) ? "mat" : varName)}（来自 {sourceTitle} 缓存 mat）", "SUCCESS");
            await CompleteNodeAsync(true, ct).ConfigureAwait(false);
            return _running;
        }

        if (!MatSourceConfig(sourceNodeId, out var varName2, out var serverId))
        {
            EmitLog("显示界面失败: mat 来源无效或未配置 mat 变量", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var server = ResolveVisionServer(serverId);
        if (server == null)
        {
            EmitLog("显示界面失败: 上游视觉服务器无效", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var parameters = new JsonObject { ["var_name"] = varName2 };
        var timeout = VisionReadTimeoutMs(node, WaitKind.DisplayView);
        if (!await SendVisionCommandAsync(WaitKind.DisplayView, "read_var", parameters, timeout, ct).ConfigureAwait(false))
        {
            EmitLog("显示界面失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        EmitLog($"显示界面: 从 {sourceTitle} 读取 mat({varName2})", "INFO");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteReadVisionVarAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var server = ResolveVisionServer(config["serverId"]?.ToString());
        if (server == null)
        {
            EmitLog("读视觉变量失败: 未配置视觉服务器", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var varName = config["varName"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(varName))
        {
            EmitLog("读视觉变量失败: 未配置变量名", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var parameters = new JsonObject { ["var_name"] = varName };
        var valueType = config["valueType"]?.ToString();
        if (!string.IsNullOrEmpty(valueType))
            parameters["type"] = valueType;

        var timeout = VisionReadTimeoutMs(node, WaitKind.VisionRead);
        if (!await SendVisionCommandAsync(WaitKind.VisionRead, "read_var", parameters, timeout, ct).ConfigureAwait(false))
        {
            EmitLog("读视觉变量失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteWriteVisionVarAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var server = ResolveVisionServer(config["serverId"]?.ToString());
        if (server == null)
        {
            EmitLog("写视觉变量失败: 未配置视觉服务器", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var varName = config["varName"]?.ToString() ?? string.Empty;
        var writeValue = FlowNodeInputBinding.ResolveInputBindingValue(
            config, "value", FlowPortValueType.String, node.Id, _nodes, _predecessors, _context,
            out var valueOk, out var valueError);

        if (string.IsNullOrEmpty(varName))
        {
            EmitLog("写视觉变量失败: 未配置变量名", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!valueOk)
        {
            EmitLog($"写视觉变量失败: {valueError}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var parameters = new JsonObject
        {
            ["var_name"] = varName,
            ["var_value"] = writeValue,
        };
        var valueType = config["valueType"]?.ToString();
        if (!string.IsNullOrEmpty(valueType))
            parameters["type"] = valueType;

        if (!await SendVisionCommandAsync(WaitKind.VisionWrite, "write_var", parameters, VisionResponseTimeoutMs, ct).ConfigureAwait(false))
        {
            EmitLog("写视觉变量失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteConvertAngleAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var sourceId = config["sourceNodeId"]?.ToString()?.Trim() ?? string.Empty;
        var inputText = ResolveAngleInput(node, out var inputOk);
        if (!inputOk)
        {
            EmitLog("转角度失败: 无法获取输入角度，请配置固定角度或连接上游节点", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!string.IsNullOrEmpty(sourceId))
        {
            var hasUpstream = _context.ContainsKey($"out_{sourceId}")
                              && !string.IsNullOrWhiteSpace(_context[$"out_{sourceId}"]?.ToString());
            if (!hasUpstream)
                EmitLog($"转角度: 上游节点暂无输出，使用固定角度 {inputText}°", "WARNING");
        }

        var inputAngle = AngleConverter.ParseDegrees(inputText, out var parseOk);
        if (!parseOk)
        {
            EmitLog($"转角度失败: 输入值无效 {inputText}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (inputAngle < 0.0)
        {
            EmitLog($"转角度失败: 输入角度不能为负值 ({inputText}°)", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var targetAngle = AngleConverter.MotorTargetDegrees(inputAngle);
        var targetText = AngleConverter.FormatDegrees(targetAngle, 3);
        if (targetAngle < 0.0)
        {
            EmitLog($"转角度失败: 目标角度不能为负值 ({targetText}°)", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var portId = config["serialPortId"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(portId))
        {
            EmitLog("转角度失败: 未选择串口", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var speedUi = config["speed"]?.GetValue<double>() ?? 100.0;
        if (speedUi > 100.0)
            speedUi = speedUi * 100.0 / 6000.0;
        var speed = (float)speedUi;

        var currentAngle = _settings.MotorCurrentAngle(portId);
        if (!_settings.MoveMotorToTarget(portId, speed, targetAngle, out var errorMessage))
        {
            EmitLog($"转角度发送失败: {errorMessage}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        _context["lastConvertedAngle"] = targetText;
        _context[$"angle_{node.Id}"] = targetText;
        EmitLog($"转角度: 当前 {AngleConverter.FormatDegrees(currentAngle, 3)}° → 目标 {targetText}°，帧内发送绝对角 {targetText}°，转完当前角度已更新为 {targetText}° (速度 {speed}%)", "SUCCESS");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteHomeAngleAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var sourceId = config["sourceNodeId"]?.ToString()?.Trim() ?? string.Empty;
        var inputText = ResolveAngleInput(node, out var inputOk);
        if (!inputOk)
        {
            EmitLog("回零点失败: 无法获取输入角度，请配置固定角度或连接上游节点", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!string.IsNullOrEmpty(sourceId))
        {
            var hasUpstream = _context.ContainsKey($"out_{sourceId}")
                              && !string.IsNullOrWhiteSpace(_context[$"out_{sourceId}"]?.ToString());
            if (!hasUpstream)
                EmitLog($"回零点: 上游节点暂无输出，使用固定角度 {inputText}°", "WARNING");
        }

        var homingAngle = AngleConverter.ParseDegrees(inputText, out var parseOk);
        if (!parseOk)
        {
            EmitLog($"回零点失败: 输入值无效 {inputText}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var portId = config["serialPortId"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(portId))
        {
            EmitLog("回零点失败: 未选择串口", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var speedUi = config["speed"]?.GetValue<double>() ?? 100.0;
        if (speedUi > 100.0)
            speedUi = speedUi * 100.0 / 6000.0;
        var speed = (float)speedUi;

        if (!_settings.MoveMotorHome(portId, speed, AngleConverter.MotorTargetDegrees(homingAngle), out var errorMessage))
        {
            EmitLog($"回零点发送失败: {errorMessage}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        _context["lastConvertedAngle"] = "0";
        _context[$"angle_{node.Id}"] = "0";
        EmitLog($"回零点: 已发送转动 {AngleConverter.FormatDegrees(homingAngle)}°，当前角度已标为 0 (速度 {speed}%)", "SUCCESS");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task<bool> ExecuteSaveImageAsync(RuntimeFlowNode node, JsonObject config, CancellationToken ct)
    {
        var savePath = ResolveSaveImagePath(node, out var pathError);
        if (string.IsNullOrEmpty(savePath))
        {
            EmitLog($"存图失败: {pathError}", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var sourceNodeId = ResolveMatSourceNodeId(node);
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            EmitLog("存图失败: 未选择 mat 来源", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var sourceNode = _nodes.GetValueOrDefault(sourceNodeId);
        var sourceTitle = string.IsNullOrEmpty(sourceNode?.Title) ? sourceNodeId[..Math.Min(8, sourceNodeId.Length)] : sourceNode.Title;
        var imageData = CachedMatImage(sourceNodeId);

        if (imageData.Length > 0)
        {
            if (!ImagePathHelper.SaveImageData(imageData, savePath, out var saveError))
            {
                EmitLog($"存图失败: {saveError}", "ERROR");
                await CompleteNodeAsync(false, ct).ConfigureAwait(false);
                return false;
            }

            _context["lastSavedImagePath"] = savePath;
            _context[$"imagePath_{node.Id}"] = savePath;
            EmitLog($"存图成功: {savePath}（来自 {sourceTitle} 缓存 mat）", "SUCCESS");
            await CompleteNodeAsync(true, ct).ConfigureAwait(false);
            return _running;
        }

        if (!MatSourceConfig(sourceNodeId, out var varName, out var serverId))
        {
            EmitLog("存图失败: mat 来源无效或未配置 mat 变量", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        var server = ResolveVisionServer(serverId);
        if (server == null)
        {
            EmitLog("存图失败: 上游视觉服务器无效", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        if (!await EnsureRunnerConnectedAsync(server, ct).ConfigureAwait(false))
        {
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        _pendingSavePath = savePath;
        var parameters = new JsonObject { ["var_name"] = varName };
        var timeout = VisionReadTimeoutMs(node, WaitKind.SaveImage);
        if (!await SendVisionCommandAsync(WaitKind.SaveImage, "read_var", parameters, timeout, ct).ConfigureAwait(false))
        {
            _pendingSavePath = string.Empty;
            EmitLog("存图失败: 视觉命令失败或超时", "ERROR");
            await CompleteNodeAsync(false, ct).ConfigureAwait(false);
            return false;
        }

        EmitLog($"存图: 从 {sourceTitle} 读取 mat({varName})，保存到 {savePath}", "INFO");
        await CompleteNodeAsync(true, ct).ConfigureAwait(false);
        return _running;
    }

    private async Task CompleteNodeAsync(bool success, CancellationToken ct)
    {
        if (!_running)
            return;

        if (++_nodeStepCount > MaxFlowSteps)
        {
            EmitLog($"流程执行步数超过 {MaxFlowSteps}，可能存在环路，已中止", "ERROR");
            await FinishFlowAsync(false, ct).ConfigureAwait(false);
            return;
        }

        var node = _nodes.GetValueOrDefault(_currentNodeId);
        if (node == null)
        {
            await FinishFlowAsync(false, ct).ConfigureAwait(false);
            return;
        }

        if (success)
            StoreNodeOutput(node);
        EmitNodeFinished(node.Id, success);

        if (_singleNodeMode)
        {
            await FinishFlowAsync(success, ct).ConfigureAwait(false);
            return;
        }

        _scheduledOrFinished.Add(node.Id);
        NotifyPredecessorFinished(node.Id);
        await TryRunNextReadyNodeAsync(ct).ConfigureAwait(false);
    }

    private async Task FinishFlowAsync(bool success, CancellationToken ct)
    {
        if (!_running)
            return;

        ResetAsyncWaitState();

        if (_savedFlows.Count > 0)
        {
            var subFlowId = _flowId;
            var subFlowName = _flowName;
            EmitLog($"子流程「{subFlowName}」{(success ? "运行完成" : "运行失败")}", success ? "SUCCESS" : "ERROR");
            EmitFlowFinished(subFlowId, success);

            _running = false;
            _singleNodeMode = false;
            _nodeStartMs.Clear();
            _singleNodeTitle = string.Empty;
            await ResumeParentFlowAfterSubFlowAsync(success, ct).ConfigureAwait(false);
            return;
        }

        _running = false;
        _singleNodeMode = false;
        _nodeStartMs.Clear();
        ResetDagScheduler();

        string flowLabel;
        if (!string.IsNullOrEmpty(_singleNodeTitle))
        {
            flowLabel = $"节点「{_singleNodeTitle}」";
            _singleNodeTitle = string.Empty;
        }
        else if (string.IsNullOrEmpty(_flowName))
        {
            flowLabel = "单节点";
        }
        else
        {
            flowLabel = $"流程「{_flowName}」";
        }

        EmitLog($"{flowLabel}{(success ? "运行完成" : "运行失败")}", success ? "SUCCESS" : "ERROR");
        EmitFlowFinished(_flowId, success);
    }

    private async Task SkipDisabledNodeAsync(RuntimeFlowNode node, CancellationToken ct)
    {
        EmitLog($"跳过已禁用模块: {node.Title}", "WARNING");
        EmitNodeFinished(node.Id, true);

        if (_singleNodeMode)
        {
            await FinishFlowAsync(true, ct).ConfigureAwait(false);
            return;
        }

        _scheduledOrFinished.Add(node.Id);
        NotifyPredecessorFinished(node.Id);
        await TryRunNextReadyNodeAsync(ct).ConfigureAwait(false);
    }

    private async Task ResumeParentFlowAfterSubFlowAsync(bool subFlowSuccess, CancellationToken ct)
    {
        if (_savedFlows.Count == 0)
            return;

        var saved = _savedFlows.Pop();
        _flowId = saved.FlowId;
        _flowName = saved.FlowName;
        _nodes = saved.Nodes;
        _context = saved.Context;
        _predecessors = saved.Predecessors;
        _requiredPredCount = saved.RequiredPredCount;
        _completedPredCount = saved.CompletedPredCount;
        _scheduledOrFinished = saved.ScheduledOrFinished;
        _readyQueue = new Queue<string>(saved.ReadyQueue);
        _activeNodeIds = saved.ActiveNodeIds;
        _branchTakenTargetByNode = saved.BranchTakenTargetByNode;

        EmitLog(
            subFlowSuccess ? "子流程完成，主流程继续" : "子流程失败，主流程继续执行后续模块",
            subFlowSuccess ? "INFO" : "WARNING");

        _running = true;
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingRequestId = string.Empty;

        if (!string.IsNullOrEmpty(saved.PausedNodeId))
        {
            _scheduledOrFinished.Add(saved.PausedNodeId);
            if (!string.IsNullOrEmpty(saved.ResumeNodeId))
                _branchTakenTargetByNode[saved.PausedNodeId] = saved.ResumeNodeId;
            NotifyPredecessorFinished(saved.PausedNodeId);
        }
        else if (!string.IsNullOrEmpty(saved.ResumeNodeId)
                 && !_scheduledOrFinished.Contains(saved.ResumeNodeId)
                 && IsRunnableReady(saved.ResumeNodeId))
        {
            _readyQueue.Enqueue(saved.ResumeNodeId);
        }

        await TryRunNextReadyNodeAsync(ct).ConfigureAwait(false);
    }

    private async Task<bool> SendVisionCommandAsync(
        WaitKind kind,
        string command,
        JsonObject parameters,
        int timeoutMs,
        CancellationToken ct)
    {
        _waitKind = kind;
        if (!string.IsNullOrEmpty(_activeServerId))
            _vision.ClearServerReceiveBuffer(_activeServerId);

        var requestId = await _vision.SendCommandAsync(_activeServerId!, command, parameters, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(requestId))
        {
            _waitKind = WaitKind.None;
            _activeServerId = null;
            _pendingRequestId = string.Empty;
            return false;
        }

        _pendingRequestId = requestId;
        _responseTcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            if (kind == WaitKind.VisionProcess && command == "run_once")
            {
                var firstResponse = await WaitWithTimeoutAsync(_responseTcs.Task, timeoutMs, ct).ConfigureAwait(false);
                ApplyVisionProcessStarted(firstResponse);
                if (!_awaitingVisionProcessComplete)
                    return false;

                _statusUpdateTcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
                await WaitWithTimeoutAsync(_statusUpdateTcs.Task, VisionProcessCompleteTimeoutMs, ct).ConfigureAwait(false);
                _context[$"visionProcessResult_{_currentNodeId}"] = "completed";
                _context["lastVisionResult"] = "completed";
                _awaitingVisionProcessComplete = false;
                _waitKind = WaitKind.None;
                _activeServerId = null;
                return true;
            }

            var response = await WaitWithTimeoutAsync(_responseTcs.Task, timeoutMs, ct).ConfigureAwait(false);
            return ApplyVisionResponse(kind, response);
        }
        catch (TimeoutException)
        {
            var timeoutMessage = _awaitingVisionProcessComplete
                ? "等待视觉处理完成超时（未收到 status_update completed）"
                : "等待视觉服务器响应超时";
            EmitLog(timeoutMessage, "ERROR");
            _awaitingVisionProcessComplete = false;
            _waitKind = WaitKind.None;
            _activeServerId = null;
            _pendingRequestId = string.Empty;
            _pendingSavePath = string.Empty;
            return false;
        }
        finally
        {
            _responseTcs = null;
            _statusUpdateTcs = null;
        }
    }

    private void ApplyVisionProcessStarted(JsonObject response)
    {
        var message = response["message"]?.ToString() ?? string.Empty;
        _context["lastVisionResult"] = message;
        _context[$"visionProcessResult_{_currentNodeId}"] = message;
        _awaitingVisionProcessComplete = true;
        _waitKind = WaitKind.VisionProcess;
        EmitLog($"视觉处理: {(string.IsNullOrEmpty(message) ? "单次运行已启动" : message)}，等待 status_update(completed)...", "INFO");
    }

    private bool ApplyVisionResponse(WaitKind kind, JsonObject response)
    {
        var command = response["command"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(command) && response.ContainsKey("var_value"))
            command = "read_var";

        if (kind == WaitKind.VisionRead && command == "read_var")
            return ApplyVisionReadResponse(response);

        if (kind == WaitKind.SaveImage && command == "read_var")
            return ApplySaveImageResponse(response);

        if (kind == WaitKind.DisplayView && command == "read_var")
            return ApplyDisplayViewResponse(response);

        if (kind == WaitKind.VisionWrite && command == "write_var")
        {
            var message = response["message"]?.ToString() ?? string.Empty;
            var varName = response["var_name"]?.ToString() ?? response["name"]?.ToString() ?? string.Empty;
            EmitLog($"写视觉变量 {varName} 成功{(string.IsNullOrEmpty(message) ? string.Empty : $": {message}")}", "SUCCESS");
            _waitKind = WaitKind.None;
            _activeServerId = null;
            return true;
        }

        EmitLog($"视觉命令响应无法识别: command={(string.IsNullOrEmpty(command) ? "(空)" : command)}, waitKind={(int)kind}", "ERROR");
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingSavePath = string.Empty;
        return false;
    }

    private bool ApplyVisionReadResponse(JsonObject response)
    {
        var varName = response["var_name"]?.ToString() ?? string.Empty;
        var varValue = response["var_value"];

        if (IsImageVarResponse(response, varValue))
        {
            var imageData = Convert.FromBase64String(varValue?.ToString() ?? string.Empty);
            CacheMatImage(_currentNodeId, imageData, varName);
            _context["lastImageVar"] = varName;
            _context[$"vision_{varName}"] = $"(mat, {imageData.Length} bytes)";

            if (_nodes.TryGetValue(_currentNodeId, out var currentNode) && currentNode.Type == FlowNodeType.ReadImage)
                _context[$"readImageValue_{_currentNodeId}"] = varName;

            EmitLog($"读取 mat 变量 {varName}（{imageData.Length} bytes，已缓存）", "SUCCESS");
        }
        else
        {
            var text = varValue?.ToString() ?? string.Empty;
            _context["lastVisionResult"] = text;
            _context["lastVisionVarValue"] = text;
            _context[$"vision_{varName}"] = text;
            EmitLog($"读视觉变量 {varName} = {text}", "SUCCESS");
        }

        _waitKind = WaitKind.None;
        _activeServerId = null;
        return true;
    }

    private bool ApplySaveImageResponse(JsonObject response)
    {
        var varName = response["var_name"]?.ToString() ?? string.Empty;
        var varValue = response["var_value"];

        if (!IsImageVarResponse(response, varValue))
        {
            EmitLog($"存图失败: 变量 {varName} 不是 mat/image 类型", "ERROR");
            _waitKind = WaitKind.None;
            _activeServerId = null;
            _pendingSavePath = string.Empty;
            return false;
        }

        var imageData = Convert.FromBase64String(varValue?.ToString() ?? string.Empty);
        var saveNode = _nodes.GetValueOrDefault(_currentNodeId);
        var sourceNodeId = saveNode != null ? ResolveMatSourceNodeId(saveNode) : string.Empty;
        if (!string.IsNullOrEmpty(sourceNodeId))
            CacheMatImage(sourceNodeId, imageData, varName);

        if (!ImagePathHelper.SaveImageData(imageData, _pendingSavePath, out var saveError))
        {
            EmitLog($"存图失败: {saveError}", "ERROR");
            _waitKind = WaitKind.None;
            _activeServerId = null;
            _pendingSavePath = string.Empty;
            return false;
        }

        _context["lastSavedImagePath"] = _pendingSavePath;
        if (saveNode != null)
            _context[$"imagePath_{saveNode.Id}"] = _pendingSavePath;

        EmitLog($"存图成功: {_pendingSavePath}", "SUCCESS");
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingSavePath = string.Empty;
        return true;
    }

    private bool ApplyDisplayViewResponse(JsonObject response)
    {
        var varName = response["var_name"]?.ToString() ?? string.Empty;
        var varValue = response["var_value"];

        if (!IsImageVarResponse(response, varValue))
        {
            EmitLog($"显示界面失败: 变量 {varName} 不是 mat/image 类型", "ERROR");
            _waitKind = WaitKind.None;
            _activeServerId = null;
            return false;
        }

        var imageData = Convert.FromBase64String(varValue?.ToString() ?? string.Empty);
        CacheMatImage(_currentNodeId, imageData, varName);
        _context[$"displayValue_{_currentNodeId}"] = varName;
        var displayNode = _nodes.GetValueOrDefault(_currentNodeId);
        if (displayNode != null)
            EmitDisplayViewImage(_pendingWindowIndex, imageData, varName, displayNode);

        EmitLog($"显示界面: 窗口 {_pendingWindowIndex + 1} 显示 {varName}", "SUCCESS");
        _waitKind = WaitKind.None;
        _activeServerId = null;
        return true;
    }

    private static async Task<JsonObject> WaitWithTimeoutAsync(Task<JsonObject> task, int timeoutMs, CancellationToken ct)
    {
        var delay = Task.Delay(timeoutMs, ct);
        var completed = await Task.WhenAny(task, delay).ConfigureAwait(false);
        if (completed != task)
            throw new TimeoutException();
        return await task.ConfigureAwait(false);
    }

    private void OnVisionResponse(object? sender, VisionResponseEventArgs e)
    {
        if (!_running)
            return;
        if (!string.IsNullOrEmpty(_activeServerId) && e.ServerId != _activeServerId)
            return;

        var response = e.Response;
        var command = response["command"]?.ToString() ?? string.Empty;
        if (command == "heartbeat")
            return;

        if (command == "status_update" && _awaitingVisionProcessComplete)
        {
            HandleVisionProcessStatusUpdate(response);
            return;
        }

        if (_waitKind == WaitKind.None)
            return;

        if (!string.IsNullOrEmpty(_pendingRequestId))
        {
            var responseId = response["request_id"]?.ToString() ?? string.Empty;
            if (responseId != _pendingRequestId)
                return;
        }

        var success = response["success"]?.GetValue<bool>() ?? true;
        if (!success)
        {
            var error = response["error"]?.ToString() ?? "未知错误";
            EmitLog($"视觉命令失败: {error}", "ERROR");
            _waitKind = WaitKind.None;
            _activeServerId = null;
            _pendingRequestId = string.Empty;
            _pendingSavePath = string.Empty;
            _responseTcs?.TrySetException(new InvalidOperationException(error));
            return;
        }

        AcknowledgeVisionResponse();
        _responseTcs?.TrySetResult(response);
    }

    private void HandleVisionProcessStatusUpdate(JsonObject response)
    {
        var status = response["status"] as JsonObject;
        var execState = status?["execution_state"]?.ToString()?.Trim().ToLowerInvariant() ?? string.Empty;

        if (execState == "completed")
        {
            EmitLog("视觉处理: 执行完成 (execution_state=completed)", "SUCCESS");
            _statusUpdateTcs?.TrySetResult(response);
            return;
        }

        if (execState == "error")
        {
            EmitLog("视觉处理: 执行出错 (execution_state=error)", "ERROR");
            _statusUpdateTcs?.TrySetException(new InvalidOperationException("vision process error"));
        }
    }

    private void PrepareBranchInputs(RuntimeFlowNode branchNode)
    {
        var inputSourceNodeIds = new HashSet<string>();
        if (branchNode.Config is JsonObject config && config["branches"] is JsonArray branches)
        {
            foreach (var value in branches)
            {
                if (value is JsonObject entry)
                {
                    var sourceNodeId = entry["sourceNodeId"]?.ToString();
                    if (!string.IsNullOrEmpty(sourceNodeId))
                        inputSourceNodeIds.Add(sourceNodeId);
                }
            }
        }

        foreach (var candidate in _nodes.Values)
        {
            if (candidate.Type is not (FlowNodeType.ReadPlc or FlowNodeType.ReadVisionVar))
                continue;
            if (candidate.Type == FlowNodeType.ReadVisionVar && IsMatReadVisionVarNode(candidate))
                continue;
            if (candidate.NextIds.Contains(branchNode.Id))
                inputSourceNodeIds.Add(candidate.Id);
        }

        foreach (var nodeId in inputSourceNodeIds)
        {
            if (!_nodes.TryGetValue(nodeId, out var sourceNode))
                continue;

            string? readError = null;
            var readOk = sourceNode.Type switch
            {
                FlowNodeType.ReadPlc => ReadPlcNodeValue(sourceNode, out readError),
                FlowNodeType.ReadVisionVar => ReadVisionVarNodeValueSync(sourceNode, out readError),
                _ => false,
            };

            if (!readOk && !_context.ContainsKey($"out_{nodeId}"))
            {
                var sourceLabel = sourceNode.Type == FlowNodeType.ReadPlc ? "读 PLC" : "读视觉变量";
                EmitLog($"分支: 读取 {sourceLabel}「{sourceNode.Title}」失败: {readError}，跳过该输入", "WARNING");
            }
        }
    }

    private bool ReadPlcNodeValue(RuntimeFlowNode readPlcNode, out string? errorMessage)
    {
        errorMessage = null;
        if (readPlcNode.Type != FlowNodeType.ReadPlc)
        {
            errorMessage = "输入源不是读 PLC 模块";
            return false;
        }

        if (_context.ContainsKey($"nodeOut_{readPlcNode.Id}"))
            return true;

        var config = readPlcNode.Config as JsonObject ?? new JsonObject();
        var variableIds = FlowReadPlcConfig.GetReadVariableIds(config);
        if (variableIds.Count == 0)
        {
            errorMessage = $"读 PLC 模块「{readPlcNode.Title}」未配置变量";
            return false;
        }

        var outputs = new JsonObject();
        string? firstValue = null;
        string? firstId = null;
        foreach (var variableId in variableIds)
        {
            var entry = _settings.FindPlcVariable(variableId);
            if (entry == null)
            {
                errorMessage = $"读 PLC 模块「{readPlcNode.Title}」变量 {variableId} 不存在";
                return false;
            }

            if (!_plc.ReadVariable(entry, out var value, out var readError))
            {
                errorMessage = readError;
                return false;
            }

            value = FlowReadPlcConfig.NormalizeReadValue(entry, value);
            _context[$"plc_{entry.Id}"] = value;
            outputs[FlowReadPlcConfig.SourceKeyForVariable(entry.Id)] = value;
            firstValue ??= value;
            firstId ??= entry.Id;
        }

        if (firstValue != null)
        {
            _context["lastPlcValue"] = firstValue;
            _context[$"out_{readPlcNode.Id}"] = firstValue;
            outputs["value"] = firstValue;
        }

        if (!string.IsNullOrEmpty(firstId))
            outputs["variableId"] = firstId;

        SetNodeOutputs(readPlcNode.Id, outputs);
        return true;
    }

    private bool ReadVisionVarNodeValueSync(RuntimeFlowNode readVisionNode, out string? errorMessage)
    {
        errorMessage = null;
        if (readVisionNode.Type != FlowNodeType.ReadVisionVar)
        {
            errorMessage = "输入源不是读视觉变量模块";
            return false;
        }

        if (IsMatReadVisionVarNode(readVisionNode))
        {
            errorMessage = "分支条件不支持 mat/image 类型视觉变量";
            return false;
        }

        if (_context.ContainsKey($"out_{readVisionNode.Id}"))
            return true;

        var config = readVisionNode.Config as JsonObject ?? new JsonObject();
        var varName = config["varName"]?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(varName))
        {
            errorMessage = $"读视觉变量模块「{readVisionNode.Title}」未配置变量名";
            return false;
        }

        var server = ResolveVisionServer(config["serverId"]?.ToString());
        if (server == null)
        {
            errorMessage = $"读视觉变量模块「{readVisionNode.Title}」未配置视觉服务器";
            return false;
        }

        var connect = _vision.EnsureServerConnectedAsync(server.Id).GetAwaiter().GetResult();
        if (!connect.Ok)
        {
            errorMessage = connect.Error;
            return false;
        }

        var parameters = new JsonObject { ["var_name"] = varName };
        var valueType = config["valueType"]?.ToString();
        if (!string.IsNullOrEmpty(valueType))
            parameters["type"] = valueType;

        var syncResult = _vision.SendCommandSyncAsync(server.Id, "read_var", parameters, VisionResponseTimeoutMs)
            .GetAwaiter().GetResult();

        if (!syncResult.Ok)
        {
            errorMessage = string.IsNullOrEmpty(syncResult.Error)
                ? $"读取视觉变量 {varName} 超时"
                : syncResult.Error;
            return false;
        }

        var response = syncResult.Response;
        if (response["success"]?.GetValue<bool>() == false)
        {
            errorMessage = response["error"]?.ToString() ?? "读取视觉变量失败";
            return false;
        }

        var varValue = response["var_value"];
        if (IsImageVarResponse(response, varValue))
        {
            errorMessage = "分支条件不支持 mat/image 类型视觉变量";
            return false;
        }

        var value = varValue?.ToString() ?? string.Empty;
        _context["lastVisionVarValue"] = value;
        _context["lastVisionResult"] = value;
        _context[$"vision_{varName}"] = value;
        _context[$"out_{readVisionNode.Id}"] = value;

        var outputs = new JsonObject
        {
            ["value"] = value,
            ["varName"] = varName,
        };
        if (!string.IsNullOrEmpty(valueType))
            outputs["valueType"] = valueType;
        SetNodeOutputs(readVisionNode.Id, outputs);
        return true;
    }

    private BranchMatchResult ResolveBranchMatch(RuntimeFlowNode node)
    {
        var matches = ResolveAllBranchMatches(node);
        return matches.Count > 0 ? matches[0] : new BranchMatchResult();
    }

    private List<BranchMatchResult> ResolveAllBranchMatches(RuntimeFlowNode node)
    {
        var results = new List<BranchMatchResult>();
        if (node.Config is not JsonObject config || config["branches"] is not JsonArray branches)
            return results;

        for (var i = 0; i < branches.Count; i++)
        {
            if (branches[i] is not JsonObject branchConfig)
                continue;
            if (!EvaluateBranchEntry(node, branchConfig))
                continue;

            var targetId = ResolveBranchTargetId(node, i);
            var branchName = branchConfig["name"]?.ToString() ?? $"分支{i + 1}";
            var targetTitle = _nodes.GetValueOrDefault(targetId)?.Title ?? "未连接";
            EmitLog($"分支命中: 第 {i + 1} 行「{branchName}」→ 连线 {i + 1}「{targetTitle}」", "INFO");
            results.Add(new BranchMatchResult
            {
                Matched = true,
                BranchIndex = i,
                BranchName = branchName,
                TargetId = targetId,
            });
        }

        return results;
    }

    private void StartBranchSubgraphOnThread(BranchMatchResult match, CancellationToken ct)
    {
        var snapshot = CaptureBranchForkSnapshot();
        var targetTitle = _nodes.GetValueOrDefault(match.TargetId)?.Title ?? match.TargetId;
        EmitLog($"分支: 第 {match.BranchIndex + 1} 分支「{match.BranchName}」→ {targetTitle}（后台线程）", "INFO");

        _ = Task.Run(async () =>
        {
            try
            {
                var engine = new FlowEngine(_plc, _vision, _settings);
                WireBranchEngineEvents(engine, match);
                await engine.RunBranchSubgraphAsync(
                    _flowId,
                    _flowName,
                    snapshot.Nodes,
                    snapshot.Predecessors,
                    snapshot.Context,
                    snapshot.MatCache,
                    snapshot.MatVarCache,
                    match.TargetId,
                    match.BranchName,
                    ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                EmitLog($"分支「{match.BranchName}」后台执行异常: {ex.Message}", "ERROR");
            }
        }, ct);
    }

    private void WireBranchEngineEvents(FlowEngine engine, BranchMatchResult match)
    {
        engine.LogMessage += (_, e) => LogMessage?.Invoke(this, e);
        engine.NodeStarted += (_, e) => NodeStarted?.Invoke(this, e);
        engine.NodeFinished += (_, e) => NodeFinished?.Invoke(this, e);
        engine.DisplayImageAt += (_, e) => DisplayImageAt?.Invoke(this, e);
        engine.FlowFinished += (_, e) =>
            EmitLog(
                $"分支「{match.BranchName}」后台路径{(e.Success ? "完成" : "失败")}",
                e.Success ? "SUCCESS" : "ERROR");
    }

    private async Task RunBranchSubgraphAsync(
        string flowId,
        string flowName,
        Dictionary<string, RuntimeFlowNode> nodes,
        Dictionary<string, List<string>> predecessors,
        Dictionary<string, object?> context,
        Dictionary<string, byte[]> matCache,
        Dictionary<string, string> matVarCache,
        string startNodeId,
        string branchLabel,
        CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            if (_running)
                return;
        }

        _flowId = flowId;
        _flowName = $"{flowName} · {branchLabel}";
        _nodes = nodes;
        _predecessors = predecessors;
        _context = context;
        _matCache = matCache;
        _matVarCache = matVarCache;
        _singleNodeMode = false;
        _singleNodeTitle = string.Empty;
        ResetAsyncWaitState();

        if (!_nodes.ContainsKey(startNodeId))
        {
            EmitLog($"分支后台路径起点不存在: {branchLabel}", "ERROR");
            return;
        }

        ResetDagScheduler();
        var scope = CollectDownstreamNodeIds(startNodeId);
        if (!InitDagScheduler(scope))
        {
            EmitLog($"分支后台路径调度失败: {branchLabel}", "ERROR");
            return;
        }

        if (_readyQueue.Count == 0)
        {
            EmitLog($"分支后台路径没有可运行模块: {branchLabel}", "WARNING");
            return;
        }

        _running = true;
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingRequestId = string.Empty;
        _nodeStepCount = 0;
        _currentNodeId = string.Empty;

        EmitLog($"分支后台路径开始: {branchLabel}", "INFO");
        await TryRunNextReadyNodeAsync(cancellationToken).ConfigureAwait(false);
    }

    private BranchForkSnapshot CaptureBranchForkSnapshot()
    {
        lock (_sync)
        {
            return new BranchForkSnapshot
            {
                Nodes = CloneNodesForBranchFork(_nodes),
                Predecessors = ClonePredecessors(_predecessors),
                Context = new Dictionary<string, object?>(_context),
                MatCache = _matCache.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value.ToArray()),
                MatVarCache = new Dictionary<string, string>(_matVarCache),
            };
        }
    }

    private static Dictionary<string, RuntimeFlowNode> CloneNodesForBranchFork(
        Dictionary<string, RuntimeFlowNode> source) =>
        source.ToDictionary(
            pair => pair.Key,
            pair => new RuntimeFlowNode
            {
                Id = pair.Value.Id,
                Type = pair.Value.Type,
                Title = pair.Value.Title,
                Config = JsonNode.Parse(pair.Value.Config.ToJsonString())!,
                PosY = pair.Value.PosY,
                NextIds = pair.Value.NextIds.ToList(),
                BranchNext = new Dictionary<int, string>(pair.Value.BranchNext),
            });

    private static Dictionary<string, List<string>> ClonePredecessors(Dictionary<string, List<string>> source) =>
        source.ToDictionary(pair => pair.Key, pair => pair.Value.ToList());

    private sealed class BranchForkSnapshot
    {
        public Dictionary<string, RuntimeFlowNode> Nodes { get; init; } = new();
        public Dictionary<string, List<string>> Predecessors { get; init; } = new();
        public Dictionary<string, object?> Context { get; init; } = new();
        public Dictionary<string, byte[]> MatCache { get; init; } = new();
        public Dictionary<string, string> MatVarCache { get; init; } = new();
    }

    private bool EvaluateBranchEntry(RuntimeFlowNode branchNode, JsonObject entry)
    {
        var op = entry["operator"]?.ToString() ?? "==";
        var compareValue = entry["compareValue"]?.ToString()?.Trim() ?? string.Empty;
        var sourceNodeId = entry["sourceNodeId"]?.ToString() ?? string.Empty;
        var actual = BranchEntryActualValue(branchNode, sourceNodeId, out var hasActual);
        if (!hasActual)
            return false;
        return CompareBranchValues(actual, compareValue, op);
    }

    private string BranchEntryActualValue(RuntimeFlowNode branchNode, string sourceNodeId, out bool hasValue)
    {
        hasValue = false;
        if (!string.IsNullOrEmpty(sourceNodeId))
        {
            var output = NodeOutputString(sourceNodeId);
            if (!string.IsNullOrEmpty(output))
            {
                hasValue = true;
                return output.Trim();
            }

            if (_nodes.TryGetValue(sourceNodeId, out var sourceNode)
                && sourceNode.Type is FlowNodeType.ReadPlc or FlowNodeType.ReadVisionVar
                && _context.TryGetValue($"out_{sourceNodeId}", out var ctxVal))
            {
                hasValue = true;
                return ctxVal?.ToString()?.Trim() ?? string.Empty;
            }
        }

        foreach (var candidate in _nodes.Values)
        {
            if (candidate.Type is not (FlowNodeType.ReadPlc or FlowNodeType.ReadVisionVar))
                continue;
            if (candidate.Type == FlowNodeType.ReadVisionVar && IsMatReadVisionVarNode(candidate))
                continue;
            if (!candidate.NextIds.Contains(branchNode.Id))
                continue;
            if (_context.TryGetValue($"out_{candidate.Id}", out var val))
            {
                hasValue = true;
                return val?.ToString()?.Trim() ?? string.Empty;
            }
        }

        if (_context.TryGetValue("lastVisionVarValue", out var lastVision))
        {
            hasValue = true;
            return lastVision?.ToString()?.Trim() ?? string.Empty;
        }

        if (_context.TryGetValue("lastPlcValue", out var lastPlc))
        {
            hasValue = true;
            return lastPlc?.ToString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }

    private static bool CompareBranchValues(string actualRaw, string expectedRaw, string op)
    {
        var actual = actualRaw.Trim();
        var expected = expectedRaw.Trim();

        if (TryParseBoolish(actual, out var actualBool) && TryParseBoolish(expected, out var expectedBool))
        {
            return op switch
            {
                "==" => actualBool == expectedBool,
                "!=" => actualBool != expectedBool,
                ">" => actualBool && !expectedBool,
                "<" => !actualBool && expectedBool,
                _ => false,
            };
        }

        if (op == "==")
        {
            if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                return true;
            if (double.TryParse(actual, out var actualNum) && double.TryParse(expected, out var expectedNum))
                return Math.Abs(actualNum - expectedNum) < 1e-9;
            return false;
        }

        if (op == "!=")
        {
            if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                return false;
            if (double.TryParse(actual, out var actualNum) && double.TryParse(expected, out var expectedNum))
                return Math.Abs(actualNum - expectedNum) >= 1e-9;
            return true;
        }

        if (double.TryParse(actual, out var aNum) && double.TryParse(expected, out var eNum))
        {
            return op switch
            {
                ">" => aNum > eNum,
                "<" => aNum < eNum,
                _ => false,
            };
        }

        return false;
    }

    private static bool TryParseBoolish(string text, out bool value)
    {
        var t = text.Trim().ToLowerInvariant();
        switch (t)
        {
            case "1" or "true" or "yes" or "on" or "是":
                value = true;
                return true;
            case "0" or "false" or "no" or "off" or "否":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private void StoreNodeOutput(RuntimeFlowNode node)
    {
        var outputs = new JsonObject();
        var nodeKey = node.Id;
        var config = node.Config as JsonObject ?? new JsonObject();

        switch (node.Type)
        {
            case FlowNodeType.ReadPlc:
            {
                var ids = FlowReadPlcConfig.GetReadVariableIds(config);
                foreach (var variableId in ids)
                {
                    var sourceKey = FlowReadPlcConfig.SourceKeyForVariable(variableId);
                    var plcValue = _context.GetValueOrDefault(sourceKey)?.ToString()
                                   ?? _context.GetValueOrDefault($"plc_{variableId}")?.ToString()
                                   ?? string.Empty;
                    outputs[sourceKey] = plcValue;
                }

                if (ids.Count > 0)
                {
                    var firstId = ids[0];
                    var firstKey = FlowReadPlcConfig.SourceKeyForVariable(firstId);
                    var firstValue = outputs[firstKey]?.ToString() ?? string.Empty;
                    outputs["value"] = firstValue;
                    outputs["variableId"] = firstId;
                }

                break;
            }
            case FlowNodeType.WritePlc:
                var writeVal = FlowNodeInputBinding.ResolveInputBindingValue(
                    config, "value", FlowPortValueType.String, node.Id, _nodes, _predecessors, _context,
                    out var wOk, out _);
                outputs["value"] = wOk ? writeVal : config["value"]?.ToString() ?? string.Empty;
                outputs["variableId"] = config["variableId"]?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.ReadVisionVar:
                var rvName = config["varName"]?.ToString() ?? string.Empty;
                var rvType = config["valueType"]?.ToString() ?? string.Empty;
                var rvValue = _context.GetValueOrDefault($"vision_{rvName}")?.ToString() ?? string.Empty;
                if (string.IsNullOrEmpty(rvValue) && IsMatReadVisionVarNode(node))
                {
                    var matData = CachedMatImage(nodeKey);
                    if (matData.Length > 0)
                        rvValue = $"(mat, {matData.Length} bytes)";
                }
                outputs["value"] = rvValue;
                if (!string.IsNullOrEmpty(rvName))
                    outputs["varName"] = rvName;
                if (!string.IsNullOrEmpty(rvType))
                    outputs["valueType"] = rvType;
                break;
            case FlowNodeType.ReadImage:
                var imgVar = config["varName"]?.ToString() ?? "image";
                var imgValue = _context.GetValueOrDefault($"readImageValue_{nodeKey}")?.ToString() ?? imgVar;
                var imgMat = CachedMatImage(nodeKey);
                if (imgMat.Length > 0)
                    imgValue = $"{imgVar} (mat, {imgMat.Length} bytes)";
                outputs["value"] = imgValue;
                outputs["varName"] = imgVar;
                break;
            case FlowNodeType.VisionProcess:
                var result = _context.GetValueOrDefault($"visionProcessResult_{nodeKey}")?.ToString() ?? string.Empty;
                outputs["value"] = string.IsNullOrEmpty(result)
                    ? _context.GetValueOrDefault("lastVisionResult")?.ToString() ?? string.Empty
                    : result;
                break;
            case FlowNodeType.DisplayView:
                var displayVar = _context.GetValueOrDefault($"displayValue_{nodeKey}")?.ToString() ?? string.Empty;
                outputs["value"] = displayVar;
                if (!string.IsNullOrEmpty(displayVar))
                    outputs["varName"] = displayVar;
                outputs["windowIndex"] = config["windowIndex"]?.GetValue<int>() ?? 0;
                var resultText = _context.GetValueOrDefault($"displayResult_{nodeKey}")?.ToString();
                if (!string.IsNullOrEmpty(resultText))
                    outputs["result"] = resultText;
                break;
            case FlowNodeType.WriteVisionVar:
                var wvVal = FlowNodeInputBinding.ResolveInputBindingValue(
                    config, "value", FlowPortValueType.String, node.Id, _nodes, _predecessors, _context,
                    out var wvOk, out _);
                outputs["value"] = wvOk ? wvVal : config["value"]?.ToString() ?? string.Empty;
                outputs["varName"] = config["varName"]?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.Delay:
                var delayText = FlowNodeInputBinding.ResolveInputBindingValue(
                    config, "delayMs", FlowPortValueType.Int, node.Id, _nodes, _predecessors, _context,
                    out var dOk, out _);
                outputs["value"] = dOk
                    ? (int.TryParse(delayText, out var d) ? d : 500)
                    : config["delayMs"]?.GetValue<int>() ?? 500;
                break;
            case FlowNodeType.Branch:
                if (NodeOutputs(nodeKey).Count > 0)
                    return;
                outputs["value"] = _context.GetValueOrDefault($"out_{nodeKey}")?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.ConvertAngle:
                outputs["value"] = _context.GetValueOrDefault($"angle_{nodeKey}")?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.HomeAngle:
                outputs["value"] = "0";
                break;
            case FlowNodeType.SaveImage:
                var path = _context.GetValueOrDefault($"imagePath_{nodeKey}")?.ToString() ?? string.Empty;
                outputs["value"] = path;
                outputs["path"] = path;
                break;
            case FlowNodeType.CSharpScript:
                FlowNodeOutputCollection.EnsureDefaultOutputs(config, node.Type);
                foreach (var entry in FlowNodeOutputCollection.GetDeclaredOutputEntries(config, node.Type))
                {
                    var scriptValue = _context.GetValueOrDefault(entry.SourceKey)?.ToString() ?? string.Empty;
                    outputs[entry.SourceKey] = scriptValue;
                }

                break;
            default:
                return;
        }

        SetNodeOutputs(nodeKey, outputs);
    }

    private JsonObject CollectRunnerNodeInputs(RuntimeFlowNode node)
    {
        var inputs = new JsonObject();
        var config = node.Config as JsonObject ?? new JsonObject();

        switch (node.Type)
        {
            case FlowNodeType.WritePlc:
            case FlowNodeType.WriteVisionVar:
                inputs["value"] = FlowNodeInputBinding.DescribeInputBinding(config, "value", node.Type);
                break;
            case FlowNodeType.Delay:
                inputs["delayMs"] = FlowNodeInputBinding.DescribeInputBinding(config, "delayMs", node.Type);
                break;
            case FlowNodeType.ConvertAngle:
            case FlowNodeType.HomeAngle:
                inputs["angle"] = FlowNodeInputBinding.DescribeInputBinding(config, "angle", node.Type);
                break;
            case FlowNodeType.ReadPlc:
                inputs["variableId"] = config["variableId"]?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.ReadVisionVar:
            case FlowNodeType.ReadImage:
            case FlowNodeType.VisionProcess:
                inputs["serverId"] = config["serverId"]?.ToString() ?? string.Empty;
                inputs["varName"] = config["varName"]?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.DisplayView:
            case FlowNodeType.SaveImage:
                inputs["sourceNodeId"] = config["sourceNodeId"]?.ToString() ?? string.Empty;
                break;
            case FlowNodeType.CSharpScript:
                foreach (var scriptInput in FlowScriptConfig.GetInputs(config))
                    inputs[scriptInput.Key] = FlowNodeInputBinding.DescribeInputBinding(config, scriptInput.Key, node.Type);
                break;
        }

        return inputs;
    }


    private void ResetDagScheduler()
    {
        _requiredPredCount.Clear();
        _completedPredCount.Clear();
        _readyQueue.Clear();
        _scheduledOrFinished.Clear();
        _activeNodeIds.Clear();
        _branchTakenTargetByNode.Clear();
    }

    private bool InitDagScheduler(HashSet<string>? scope)
    {
        _activeNodeIds = scope ?? _nodes.Keys.ToHashSet();
        _requiredPredCount = new Dictionary<string, int>();
        _completedPredCount = new Dictionary<string, int>();
        _readyQueue = new Queue<string>();
        _scheduledOrFinished = new HashSet<string>();
        _branchTakenTargetByNode = new Dictionary<string, string>();

        foreach (var nodeId in _activeNodeIds)
        {
            _completedPredCount[nodeId] = 0;
            var preds = _predecessors.GetValueOrDefault(nodeId) ?? [];
            var enabledPredCount = preds.Count(predId =>
                _activeNodeIds.Contains(predId)
                && _nodes.TryGetValue(predId, out var predNode)
                && IsNodeEnabled(predNode));
            _requiredPredCount[nodeId] = enabledPredCount;
        }

        foreach (var node in _nodes.Values
                     .Where(n => _activeNodeIds.Contains(n.Id) && !IsNodeEnabled(n))
                     .OrderBy(n => n.PosY))
        {
            MarkDisabledNodeFinished(node);
        }

        EnqueueReadyNodes();
        return true;
    }

    private void MarkDisabledNodeFinished(RuntimeFlowNode node)
    {
        if (!_scheduledOrFinished.Add(node.Id))
            return;

        EmitLog($"跳过已禁用模块: {node.Title}", "WARNING");
        NotifyPredecessorFinished(node.Id);
    }

    private void EnqueueReadyNodes()
    {
        foreach (var node in _activeNodeIds
                     .Where(id => !_scheduledOrFinished.Contains(id) && IsRunnableReady(id))
                     .Select(id => _nodes.GetValueOrDefault(id))
                     .Where(node => node != null && IsNodeEnabled(node))
                     .OrderBy(node => node!.PosY))
        {
            _readyQueue.Enqueue(node!.Id);
        }
    }

    private bool IsRunnableReady(string nodeId) =>
        _completedPredCount.GetValueOrDefault(nodeId) >= _requiredPredCount.GetValueOrDefault(nodeId);

    private async Task TryRunNextReadyNodeAsync(CancellationToken ct)
    {
        if (_waitKind != WaitKind.None)
            return;

        string? nextId = null;
        while (_readyQueue.Count > 0)
        {
            var candidate = _readyQueue.Dequeue();
            if (_scheduledOrFinished.Contains(candidate))
                continue;
            if (!_activeNodeIds.Contains(candidate))
                continue;
            if (!_nodes.TryGetValue(candidate, out var node) || !IsNodeEnabled(node))
                continue;

            nextId = candidate;
            break;
        }

        if (string.IsNullOrEmpty(nextId))
        {
            if (_readyQueue.Count == 0 && _waitKind == WaitKind.None)
                await FinishFlowAsync(true, ct).ConfigureAwait(false);
            return;
        }

        _scheduledOrFinished.Add(nextId);
        _currentNodeId = nextId;
        await RunCurrentNodeAsync(ct).ConfigureAwait(false);
    }

    private void NotifyPredecessorFinished(string finishedNodeId)
    {
        if (!_nodes.TryGetValue(finishedNodeId, out var node))
            return;

        var branchTarget = _branchTakenTargetByNode.GetValueOrDefault(finishedNodeId);
        _branchTakenTargetByNode.Remove(finishedNodeId);

        foreach (var succId in GetSuccessors(node, branchTarget))
        {
            if (!_activeNodeIds.Contains(succId))
                continue;

            _completedPredCount[succId] = _completedPredCount.GetValueOrDefault(succId) + 1;

            if (!IsRunnableReady(succId) || _scheduledOrFinished.Contains(succId))
                continue;
            if (!_nodes.TryGetValue(succId, out var succNode) || !IsNodeEnabled(succNode))
                continue;

            _readyQueue.Enqueue(succId);
        }
    }

    private IEnumerable<string> GetSuccessors(RuntimeFlowNode node, string? branchTargetId)
    {
        if (node.Type == FlowNodeType.Branch)
        {
            if (!string.IsNullOrEmpty(branchTargetId))
                yield return branchTargetId;
            yield break;
        }

        foreach (var nextId in node.NextIds)
            yield return nextId;
    }

    private HashSet<string> CollectSubgraphNodeIds(string startNodeId)
    {
        var visitedUp = new HashSet<string> { startNodeId };
        var upQueue = new Queue<string>();
        upQueue.Enqueue(startNodeId);

        while (upQueue.Count > 0)
        {
            var id = upQueue.Dequeue();
            if (!_predecessors.TryGetValue(id, out var preds))
                continue;

            foreach (var pred in preds)
            {
                if (_nodes.ContainsKey(pred) && visitedUp.Add(pred))
                    upQueue.Enqueue(pred);
            }
        }

        var subgraph = new HashSet<string>(visitedUp);
        var downQueue = new Queue<string>(visitedUp);
        while (downQueue.Count > 0)
        {
            var id = downQueue.Dequeue();
            if (!_nodes.TryGetValue(id, out var node))
                continue;

            foreach (var succ in GetSuccessors(node, null))
            {
                if (subgraph.Add(succ))
                    downQueue.Enqueue(succ);
            }
        }

        return subgraph;
    }

    private HashSet<string> CollectDownstreamNodeIds(string startNodeId)
    {
        var subgraph = new HashSet<string>();
        if (!_nodes.ContainsKey(startNodeId))
            return subgraph;

        var queue = new Queue<string>();
        queue.Enqueue(startNodeId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!subgraph.Add(id))
                continue;
            if (!_nodes.TryGetValue(id, out var node))
                continue;

            foreach (var succ in GetSuccessors(node, null))
                queue.Enqueue(succ);
        }

        return subgraph;
    }

    private static bool IsNodeEnabled(RuntimeFlowNode node)
    {
        if (node.Config is JsonObject config && config.ContainsKey("enabled"))
            return config["enabled"]?.GetValue<bool>() ?? true;
        return true;
    }

    private string ResolveBranchTargetId(RuntimeFlowNode node, int branchIndex) =>
        node.BranchNext.GetValueOrDefault(branchIndex);

    private VisionServerEntry? ResolveVisionServer(string? serverId) =>
        _settings.ServerById(serverId ?? string.Empty);

    private async Task<bool> EnsureRunnerConnectedAsync(VisionServerEntry server, CancellationToken ct)
    {
        var result = await _vision.EnsureServerConnectedAsync(server.Id, ct).ConfigureAwait(false);
        if (!result.Ok)
        {
            EmitLog(result.Error ?? "视觉服务器连接失败", "ERROR");
            _activeServerId = null;
            return false;
        }

        _activeServerId = server.Id;
        return true;
    }

    private int VisionReadTimeoutMs(RuntimeFlowNode node, WaitKind kind)
    {
        if (kind == WaitKind.VisionRead && node.Type == FlowNodeType.ReadImage)
            return VisionMatResponseTimeoutMs;
        if (kind == WaitKind.VisionRead)
        {
            var valueType = node.Config?["valueType"]?.ToString();
            if (VisionVariableFetcher.IsMatLikeType(valueType))
                return VisionMatResponseTimeoutMs;
        }

        if (kind is WaitKind.DisplayView or WaitKind.SaveImage)
            return VisionMatResponseTimeoutMs;
        return VisionResponseTimeoutMs;
    }

    private string ResolveAngleInput(RuntimeFlowNode node, out bool ok)
    {
        var config = node.Config as JsonObject ?? new JsonObject();
        var text = FlowNodeInputBinding.ResolveInputBindingValue(
            config, "angle", FlowPortValueType.Float, node.Id, _nodes, _predecessors, _context,
            out ok, out _);

        if (ok)
        {
            AngleConverter.ParseDegrees(text, out var parsed);
            if (!parsed)
            {
                ok = false;
                return string.Empty;
            }
        }

        return text;
    }

    private string ResolveSaveImagePath(RuntimeFlowNode node, out string? errorMessage)
    {
        errorMessage = null;
        var config = node.Config as JsonObject ?? new JsonObject();
        var saveFolder = config["saveFolder"]?.ToString()?.Trim() ?? string.Empty;
        JsonArray? segments = config["pathSegments"] as JsonArray;

        if (string.IsNullOrEmpty(saveFolder) && segments is { Count: > 0 } && segments[0] is JsonObject first)
        {
            if (first["type"]?.ToString() == "fixed")
            {
                var value = first["value"]?.ToString() ?? string.Empty;
                if (value.Contains('/') || value.Contains('\\'))
                {
                    saveFolder = value;
                    segments = new JsonArray();
                    for (var i = 1; i < (config["pathSegments"] as JsonArray)!.Count; i++)
                        segments.Add((config["pathSegments"] as JsonArray)![i]!.DeepClone());
                }
            }
        }

        if (string.IsNullOrEmpty(saveFolder))
        {
            errorMessage = "未选择保存文件夹";
            return string.Empty;
        }

        if (segments == null || segments.Count == 0)
        {
            errorMessage = "未配置文件名片段";
            return string.Empty;
        }

        var segmentElement = JsonSerializer.SerializeToElement(segments);
        var fileName = ImagePathHelper.ResolvePathSegments(
            segmentElement,
            ResolvePathSourceValue,
            ResolvePlcPathValue);

        if (string.IsNullOrWhiteSpace(fileName))
        {
            errorMessage = "文件名为空";
            return string.Empty;
        }

        return Path.Combine(saveFolder, fileName);
    }

    private string ResolvePathSourceValue(string sourceNodeId)
    {
        if (string.IsNullOrEmpty(sourceNodeId))
            return string.Empty;

        var output = NodeOutputString(sourceNodeId);
        if (!string.IsNullOrEmpty(output))
            return output;

        if (_nodes.TryGetValue(sourceNodeId, out var sourceNode) && sourceNode.Type == FlowNodeType.ReadPlc)
        {
            var varId = sourceNode.Config?["variableId"]?.ToString();
            if (!string.IsNullOrEmpty(varId))
                return _context.GetValueOrDefault($"plc_{varId}")?.ToString() ?? string.Empty;
        }

        return string.Empty;
    }

    private string ResolvePlcPathValue(string variableId)
    {
        if (string.IsNullOrEmpty(variableId))
            return string.Empty;
        return _context.GetValueOrDefault($"plc_{variableId}")?.ToString() ?? string.Empty;
    }

    private string? ResolveMatSourceNodeId(RuntimeFlowNode consumerNode)
    {
        var configured = consumerNode.Config?["sourceNodeId"]?.ToString()?.Trim();
        if (string.IsNullOrEmpty(configured))
            return null;
        if (_nodes.TryGetValue(configured, out var sourceNode) && IsMatReadVisionVarNode(sourceNode))
            return configured;
        return null;
    }

    private bool MatSourceConfig(string sourceNodeId, out string varName, out string serverId)
    {
        varName = string.Empty;
        serverId = string.Empty;
        if (!_nodes.TryGetValue(sourceNodeId, out var sourceNode) || !IsMatReadVisionVarNode(sourceNode))
            return false;

        varName = sourceNode.Config?["varName"]?.ToString() ?? string.Empty;
        serverId = sourceNode.Config?["serverId"]?.ToString() ?? string.Empty;
        return !string.IsNullOrEmpty(varName) && !string.IsNullOrEmpty(serverId);
    }

    private bool IsMatReadVisionVarNode(RuntimeFlowNode node)
    {
        if (node.Type != FlowNodeType.ReadVisionVar)
            return false;
        if (VisionVariableFetcher.IsMatLikeType(node.Config?["valueType"]?.ToString()))
            return true;
        return CachedMatImage(node.Id).Length > 0;
    }

    private byte[] CachedMatImage(string sourceNodeId)
    {
        if (string.IsNullOrEmpty(sourceNodeId))
            return [];
        if (_matCache.TryGetValue(sourceNodeId, out var cached))
            return cached;
        if (_context.TryGetValue($"mat_{sourceNodeId}", out var ctxMat) && ctxMat is byte[] bytes)
            return bytes;
        return [];
    }

    private void CacheMatImage(string nodeId, byte[] imageData, string varName)
    {
        if (string.IsNullOrEmpty(nodeId) || imageData.Length == 0)
            return;
        _matCache[nodeId] = imageData;
        if (!string.IsNullOrEmpty(varName))
            _matVarCache[nodeId] = varName;
        _context[$"mat_{nodeId}"] = imageData;
        if (!string.IsNullOrEmpty(varName))
            _context[$"matVar_{nodeId}"] = varName;
        _context["lastMatNodeId"] = nodeId;
    }

    private bool IsImageVarResponse(JsonObject response, JsonNode? varValue)
    {
        var varType = response["type"]?.ToString();
        if (VisionVariableFetcher.IsMatLikeType(varType))
            return true;
        var text = varValue?.ToString() ?? string.Empty;
        return text.Length > 100;
    }

    private void EmitDisplayViewImage(int windowIndex, byte[] imageData, string varName, RuntimeFlowNode node)
    {
        var showResult = false;
        var isOk = false;
        var boolSourceId = node.Config?["boolSourceNodeId"]?.ToString()?.Trim();
        if (!string.IsNullOrEmpty(boolSourceId))
        {
            if (ResolveBoolSourceValue(boolSourceId, out var boolValue, out var boolError))
            {
                showResult = true;
                isOk = boolValue;
                _context[$"displayResult_{node.Id}"] = isOk ? "OK" : "NG";
            }
            else
            {
                EmitLog($"显示界面: bool 结果读取失败（{boolError}），仅显示图像", "WARNING");
            }
        }

        DisplayImageAt?.Invoke(this, new DisplayImageEventArgs
        {
            WindowIndex = windowIndex,
            Data = imageData,
            VarName = varName,
            ShowResult = showResult,
            IsOk = isOk,
        });
    }

    private bool ResolveBoolSourceValue(string sourceNodeId, out bool value, out string? errorMessage)
    {
        value = false;
        errorMessage = null;
        if (string.IsNullOrEmpty(sourceNodeId))
        {
            errorMessage = "未配置 bool 来源";
            return false;
        }

        if (!_nodes.TryGetValue(sourceNodeId, out var sourceNode))
        {
            errorMessage = "bool 来源节点不存在";
            return false;
        }

        if (sourceNode.Type == FlowNodeType.ReadVisionVar)
        {
            if (IsMatReadVisionVarNode(sourceNode))
            {
                errorMessage = "OK/NG 来源不能是 mat/image 类型视觉变量";
                return false;
            }

            if (!ReadVisionVarNodeValueSync(sourceNode, out errorMessage))
                return false;
        }
        else
        {
            errorMessage = "OK/NG 来源必须是读视觉变量模块";
            return false;
        }

        var raw = NodeOutputString(sourceNodeId);
        if (string.IsNullOrEmpty(raw))
            raw = _context.GetValueOrDefault($"out_{sourceNodeId}")?.ToString() ?? string.Empty;
        if (string.IsNullOrEmpty(raw) && sourceNode.Type == FlowNodeType.ReadVisionVar)
        {
            var varName = sourceNode.Config?["varName"]?.ToString();
            if (!string.IsNullOrEmpty(varName))
                raw = _context.GetValueOrDefault($"vision_{varName}")?.ToString() ?? string.Empty;
        }

        if (TryParseBoolish(raw, out value))
            return true;

        if (double.TryParse(raw, out var num))
        {
            value = Math.Abs(num) >= 1e-9;
            return true;
        }

        errorMessage = $"无法解析 bool 值: {raw}";
        return false;
    }

    private void SetNodeOutputs(string nodeId, JsonObject outputs)
    {
        if (string.IsNullOrEmpty(nodeId) || outputs.Count == 0)
            return;

        _context[$"nodeOut_{nodeId}"] = outputs;
        if (outputs["value"] != null)
            _context[$"out_{nodeId}"] = outputs["value"]!.ToString();
    }

    private void SetNodeInputs(string nodeId, JsonObject inputs)
    {
        if (string.IsNullOrEmpty(nodeId) || inputs.Count == 0)
            return;
        _context[$"nodeIn_{nodeId}"] = inputs;
    }

    private void RestorePreservedOutputs(IReadOnlyDictionary<string, JsonObject>? preservedOutputs)
    {
        if (preservedOutputs == null)
            return;

        foreach (var (nodeId, outputs) in preservedOutputs)
        {
            SetNodeOutputs(nodeId, outputs);
            if (outputs["value"] != null)
            {
                var value = outputs["value"]!.ToString();
                var varName = outputs["varName"]?.ToString();
                if (!string.IsNullOrEmpty(varName))
                    _context[$"vision_{varName}"] = value;
                var variableId = outputs["variableId"]?.ToString();
                if (!string.IsNullOrEmpty(variableId))
                    _context[$"plc_{variableId}"] = value;
            }
        }
    }

    private void ClearFlowSession()
    {
        _context.Clear();
        _matCache.Clear();
        _matVarCache.Clear();
    }

    private void ResetAsyncWaitState()
    {
        _runCts?.Cancel();
        _runCts?.Dispose();
        _runCts = null;
        _waitKind = WaitKind.None;
        _activeServerId = null;
        _pendingRequestId = string.Empty;
        _pendingSavePath = string.Empty;
        _awaitingVisionProcessComplete = false;
        _responseTcs?.TrySetCanceled();
        _statusUpdateTcs?.TrySetCanceled();
        _responseTcs = null;
        _statusUpdateTcs = null;
    }

    private void AcknowledgeVisionResponse()
    {
        _pendingRequestId = string.Empty;
    }

    private void EmitLog(string message, string type) =>
        LogMessage?.Invoke(this, new FlowLogEventArgs { Message = message, Type = type });

    private void EmitFlowStarted(string flowId, string flowName) =>
        FlowStarted?.Invoke(this, new FlowLifecycleEventArgs { FlowId = flowId, FlowName = flowName });

    private void EmitFlowFinished(string flowId, bool success) =>
        FlowFinished?.Invoke(this, new FlowLifecycleEventArgs { FlowId = flowId, FlowName = _flowName, Success = success });

    private void EmitNodeStarted(string nodeId, string nodeTitle) =>
        NodeStarted?.Invoke(this, new FlowNodeEventArgs { NodeId = nodeId, NodeTitle = nodeTitle });

    private void EmitNodeFinished(string nodeId, bool success)
    {
        long durationMs = 0;
        if (_nodeStartMs.TryGetValue(nodeId, out var startTicks))
        {
            _nodeStartMs.Remove(nodeId);
            durationMs = (long)((Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency);
            if (durationMs < 0)
                durationMs = 0;
        }

        NodeFinished?.Invoke(this, new FlowNodeFinishedEventArgs
        {
            NodeId = nodeId,
            Success = success,
            DurationMs = durationMs,
        });
    }

    private enum WaitKind
    {
        None,
        Delay,
        SaveImage,
        VisionRead,
        VisionProcess,
        DisplayView,
        VisionWrite,
    }
}
