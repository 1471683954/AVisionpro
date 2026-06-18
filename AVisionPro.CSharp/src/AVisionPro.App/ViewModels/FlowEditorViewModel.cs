using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Media;
using AVisionPro.App.FlowEditor;
using AVisionPro.App.Views;
using AVisionPro.Core.Flow;
using AVisionPro.Core.Settings;
using AVisionPro.Flow;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class FlowEditorViewModel : ViewModelBase
{
    private readonly FlowRunnerManager _runner;
    private bool _switchingFlow;
    private string? _canvasFlowId;

    public FlowEditorViewModel(FlowRunnerManager runner, bool readOnly)
    {
        _runner = runner;
        ReadOnly = readOnly;
        CanvasState.ReadOnly = readOnly;
        CanvasState.Changed += OnCanvasChanged;
        CanvasState.ConnectionRejected += OnConnectionRejected;

        _runner.FlowStarted += OnFlowStarted;
        _runner.FlowFinished += OnFlowFinished;
        _runner.NodeStarted += OnNodeStarted;
        _runner.NodeFinished += OnNodeFinished;
        _runner.LogMessage += OnRunnerLog;

        InitializeEditor();
    }

    public bool HasSchemeFile => !string.IsNullOrEmpty(SchemeFilePath);

    [ObservableProperty]
    private string? _schemeFilePath;

    public event EventHandler? SchemeStateChanged;
    public event EventHandler? RequestSaveAs;

    partial void OnSchemeFilePathChanged(string? value) => SchemeStateChanged?.Invoke(this, EventArgs.Empty);

    public bool ReadOnly { get; }

    public FlowCanvasState CanvasState { get; } = new();

    public ObservableCollection<FlowDocumentViewModel> Flows { get; } = [];
    public ObservableCollection<FlowPaletteGroupViewModel> PaletteGroups { get; } = [];

    [ObservableProperty]
    private FlowDocumentViewModel? _selectedFlow;

    [ObservableProperty]
    private string _statusText = "Shift 框选多模块 · Ctrl+点击追加选择 · Delete 删除";

    [ObservableProperty]
    private IBrush _statusForeground = StatusBarColors.Neutral;

    partial void OnStatusTextChanged(string value) =>
        StatusForeground = StatusBarColors.FromMessage(value);

    [ObservableProperty]
    private string _zoomText = "100%";

    [ObservableProperty]
    private FlowNodeInfoViewModel? _selectedNodeInfo;

    [ObservableProperty]
    private bool _snapToGrid = true;

    partial void OnSnapToGridChanged(bool value)
    {
        CanvasState.SnapToGrid = value;
        CanvasState.NotifyChanged();
    }

    partial void OnSelectedFlowChanged(FlowDocumentViewModel? value)
    {
        if (_switchingFlow)
            return;

        SwitchToFlow(value);
        RunFlowCommand.NotifyCanExecuteChanged();
        SaveFlowCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanReloadScheme))]
    private void ReloadFlows()
    {
        if (string.IsNullOrEmpty(SchemeFilePath))
        {
            StatusText = "当前无已打开的方案文件";
            return;
        }

        LoadSchemeFromFile(SchemeFilePath);
    }

    private bool CanReloadScheme() => !string.IsNullOrEmpty(SchemeFilePath);

    [RelayCommand(CanExecute = nameof(CanRunFlow))]
    private void RunFlow()
    {
        if (SelectedFlow == null)
        {
            StatusText = "请先在左侧流程方案中选择要运行的流程";
            return;
        }

        StoreCurrentFlowData();
        var startNodeId = CanvasState.SelectedNodeIds.FirstOrDefault();
        StatusText = $"运行中: {SelectedFlow.Name}";
        _runner.RunFlowFromData(
            SelectedFlow.Id,
            SelectedFlow.Name,
            SelectedFlow.Graph.ToJson(),
            string.IsNullOrEmpty(startNodeId) ? null : startNodeId);
        RunFlowCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanSaveFlow))]
    private void SaveFlow()
    {
        if (string.IsNullOrEmpty(SchemeFilePath))
        {
            RequestSaveAs?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (SaveSchemeToFile(SchemeFilePath))
            StatusText = $"方案已保存：{System.IO.Path.GetFileName(SchemeFilePath)}";
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void AddFlow()
    {
        var document = new FlowDocumentViewModel
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = CreateUniqueFlowName("新流程"),
            Graph = FlowGraph.CreateEmpty(),
        };
        Flows.Add(document);
        SelectedFlow = document;
        RefreshSelectedNodeInfo();
        StatusText = $"已添加流程「{document.Name}」";
        DeleteFlowCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanDeleteFlow))]
    private void DeleteFlow()
    {
        if (SelectedFlow == null)
            return;

        if (Flows.Count <= 1)
        {
            StatusText = "至少保留一个流程";
            return;
        }

        StoreCurrentFlowData();
        var name = SelectedFlow.Name;
        var index = Flows.IndexOf(SelectedFlow);
        Flows.Remove(SelectedFlow);
        SelectedFlow = Flows[Math.Max(0, index - 1)];
        if (SelectedFlow == null)
        {
            CanvasState.LoadGraph(null);
            SelectedNodeInfo = null;
        }

        SyncRuntimeStore();
        StatusText = $"已删除流程「{name}」";
        DeleteFlowCommand.NotifyCanExecuteChanged();
    }

    public bool TryRenameFlow(FlowDocumentViewModel flow, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
            return false;

        var trimmed = newName.Trim();
        if (Flows.Any(item => !ReferenceEquals(item, flow) && item.Name == trimmed))
        {
            StatusText = "流程名称已存在";
            return false;
        }

        flow.Name = trimmed;
        flow.NotifyDisplayChanged();
        StatusText = $"流程已重命名为「{trimmed}」";
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void AddNodeAtCenter(FlowNodeType nodeType)
    {
        if (ReadOnly)
            return;

        if (EnsureActiveFlow() == null)
            return;

        StoreCurrentFlowData();
        var center = new Avalonia.Point(320, 240);
        var node = CanvasState.AddNode(nodeType, center.X, center.Y);
        CanvasState.SelectNode(node.Id);
        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
        StatusText = $"已添加模块「{node.Title}」";
    }

    [RelayCommand]
    private void FitCanvas() => RequestFitCanvas?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ZoomIn() => RequestZoom?.Invoke(this, 1.1);

    [RelayCommand]
    private void ZoomOut() => RequestZoom?.Invoke(this, 1 / 1.1);

    [RelayCommand]
    private void ResetZoom() => RequestResetZoom?.Invoke(this, EventArgs.Empty);

    public event EventHandler? RequestFitCanvas;
    public event EventHandler<double>? RequestZoom;
    public event EventHandler? RequestResetZoom;

    public void AttachCanvas(FlowCanvasControl canvas)
    {
        canvas.CanvasState = CanvasState;
        canvas.ZoomChanged += (_, _) => UpdateZoomText(canvas.CanvasState?.Zoom ?? 1.0);
        RequestFitCanvas += (_, _) => canvas.FitContent();
        RequestZoom += (_, factor) => canvas.ZoomBy(factor);
        RequestResetZoom += (_, _) => canvas.ResetZoom();
    }

    public void AddNodeAtViewportCenter(FlowNodeType nodeType, Avalonia.Point center)
    {
        if (ReadOnly)
            return;

        if (EnsureActiveFlow() == null)
            return;

        var node = CanvasState.AddNode(nodeType, center.X, center.Y);
        CanvasState.SelectNode(node.Id);
        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
    }

    public void DeleteNode(string nodeId)
    {
        if (ReadOnly || string.IsNullOrEmpty(nodeId))
            return;

        CanvasState.DeleteNode(nodeId);
        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
        StatusText = "节点已删除";
    }

    public void DeleteSelectedNodes()
    {
        if (ReadOnly || CanvasState.SelectedNodeIds.Count == 0)
            return;

        CanvasState.DeleteSelected();
        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
        StatusText = "已删除选中项";
    }

    public void SetSelectedModulesEnabled(bool enabled)
    {
        if (ReadOnly || CanvasState.SelectedNodeIds.Count == 0)
            return;

        var ids = CanvasState.SelectedNodeIds.ToList();
        CanvasState.SetModulesEnabled(ids, enabled);
        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
        StatusText = enabled ? $"已启用 {ids.Count} 个模块" : $"已禁用 {ids.Count} 个模块";
    }

    public void DeleteConnection(string fromId, string toId)
    {
        if (ReadOnly)
            return;

        CanvasState.DeleteConnection(fromId, toId);
        StoreCurrentFlowData();
        StatusText = "连线已删除";
    }

    public bool RenameNode(string nodeId, string title)
    {
        if (ReadOnly || string.IsNullOrWhiteSpace(title))
            return false;

        if (!CanvasState.RenameNode(nodeId, title))
            return false;

        StoreCurrentFlowData();
        RefreshSelectedNodeInfo();
        StatusText = $"节点已重命名为「{title.Trim()}」";
        return true;
    }

    public async Task OpenNodeSettingsAsync(FlowGraphNode node, Window owner)
    {
        var flow = EnsureActiveFlow();
        if (flow == null)
        {
            StatusText = "请先在左侧流程列表点击「＋」添加流程，或加载方案文件";
            return;
        }

        try
        {
            CanvasState.SelectNode(node.Id);
            StoreCurrentFlowData();

            var dialog = new FlowNodeSettingsWindow(
                node,
                CanvasState,
                flow.Id,
                ReadOnly,
                () => CanRunSingleNode(),
                config => RunSingleNode(node.Id, config, node.Title));

            owner.Activate();
            var result = await dialog.ShowDialog<FlowNodeSettingsResult?>(owner);
            if (result == null || ReadOnly)
                return;

            var configElement = JsonSerializer.SerializeToElement(result.Config);
            if (!CanvasState.UpdateNode(node.Id, result.Title, configElement))
                return;

            if (node.NodeType == FlowNodeType.Branch)
                CanvasState.ApplyBranchSettings(node.Id, result.Config);

            StoreCurrentFlowData();
            RefreshSelectedNodeInfo();
            StatusText = $"已保存模块「{result.Title}」设置";
        }
        catch (Exception ex)
        {
            StatusText = $"打开模块设置失败：{ex.Message}";
        }
    }

    /// <summary>保证画布有对应流程文档；若画布已有节点但未建流程，则自动创建。</summary>
    private FlowDocumentViewModel? EnsureActiveFlow()
    {
        if (SelectedFlow != null)
            return SelectedFlow;

        if (!string.IsNullOrEmpty(_canvasFlowId))
        {
            var linked = Flows.FirstOrDefault(item => item.Id == _canvasFlowId);
            if (linked != null)
            {
                _switchingFlow = true;
                SelectedFlow = linked;
                _switchingFlow = false;
                return linked;
            }
        }

        if (CanvasState.Graph.Nodes.Count == 0)
            return null;

        var document = new FlowDocumentViewModel
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = CreateUniqueFlowName("新流程"),
            Graph = CanvasState.Graph.Clone(),
        };
        Flows.Add(document);
        _switchingFlow = true;
        SelectedFlow = document;
        _switchingFlow = false;
        _canvasFlowId = document.Id;
        RunFlowCommand.NotifyCanExecuteChanged();
        SaveFlowCommand.NotifyCanExecuteChanged();
        DeleteFlowCommand.NotifyCanExecuteChanged();
        StatusText = $"已自动创建流程「{document.Name}」";
        return document;
    }

    public void RunSingleNode(string nodeId, JsonObject config, string? titleOverride = null)
    {
        if (SelectedFlow == null || ReadOnly)
            return;

        if (_runner.IsFlowRunning(SelectedFlow.Id))
        {
            StatusText = "流程正在运行，无法执行单节点调试";
            return;
        }

        var node = CanvasState.FindNode(nodeId);
        if (node == null)
            return;

        StoreCurrentFlowData();
        var title = string.IsNullOrWhiteSpace(titleOverride) ? node.Title : titleOverride.Trim();
        _runner.RunSingleNode(
            SelectedFlow.Id,
            nodeId,
            node.NodeType,
            title,
            config,
            SelectedFlow.Graph.ToJson());
        StatusText = $"单节点运行: {title}";
        RunFlowCommand.NotifyCanExecuteChanged();
    }

    public void RunSelectedNodeFromConfig()
    {
        var nodeId = CanvasState.SelectedNodeIds.FirstOrDefault();
        if (string.IsNullOrEmpty(nodeId))
            return;

        var node = CanvasState.FindNode(nodeId);
        if (node == null)
            return;

        var config = JsonNode.Parse(node.Config.GetRawText())?.AsObject() ?? new JsonObject();
        RunSingleNode(nodeId, config, node.Title);
    }

    private bool CanRunSingleNode() =>
        SelectedFlow != null && !ReadOnly && !_runner.IsFlowRunning(SelectedFlow.Id);

    public void UpdateZoomText(double zoom) =>
        ZoomText = $"{Math.Round(zoom * 100)}%";

    public string WindowTitleSuffix =>
        string.IsNullOrEmpty(SchemeFilePath)
            ? "未命名"
            : System.IO.Path.GetFileName(SchemeFilePath);

    public bool LoadSchemeFromFile(string? filePath, string? jsonContent = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(jsonContent) && string.IsNullOrWhiteSpace(filePath))
            {
                StatusText = "加载失败：未指定方案文件";
                return false;
            }

            var flows = string.IsNullOrWhiteSpace(jsonContent)
                ? FlowSchemeFile.Load(filePath!)
                : FlowSchemeFile.ParseJson(jsonContent);

            if (flows.Count == 0)
            {
                StatusText = "加载失败：方案文件中没有有效流程";
                return false;
            }

            ApplyLoadedFlows(flows);
            if (!string.IsNullOrWhiteSpace(filePath))
                SchemeFilePath = filePath;
            StatusText = $"已加载方案：{System.IO.Path.GetFileName(SchemeFilePath ?? filePath)}（{Flows.Count} 个流程）";
            SyncRuntimeStore();
            SchemeStateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            StatusText = $"加载失败：{ex.Message}";
            return false;
        }
    }

    public bool SaveSchemeToFile(string filePath)
    {
        if (ReadOnly || string.IsNullOrWhiteSpace(filePath))
            return false;

        try
        {
            StoreCurrentFlowData();
            if (Flows.Count == 0)
            {
                StatusText = "保存失败：方案中没有流程，请先添加流程";
                return false;
            }

            FlowSchemeFile.Save(filePath, ToStoreItems());
            SchemeFilePath = filePath;
            SyncRuntimeStore();
            SaveFlowCommand.NotifyCanExecuteChanged();
            SchemeStateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            StatusText = $"保存失败：{ex.Message}";
            return false;
        }
    }

    public string? BuildSchemeJson()
    {
        StoreCurrentFlowData();
        if (Flows.Count == 0)
            return null;
        return FlowSchemeFile.Serialize(ToStoreItems());
    }

    public void ApplySchemeSaved(string filePath)
    {
        SchemeFilePath = filePath;
        SyncRuntimeStore();
        SaveFlowCommand.NotifyCanExecuteChanged();
        SchemeStateChanged?.Invoke(this, EventArgs.Empty);
        StatusText = $"方案已保存：{System.IO.Path.GetFileName(filePath)}";
    }

    private void InitializeEditor()
    {
        Flows.Clear();
        PaletteGroups.Clear();
        foreach (var group in FlowNodeMetadata.GetPaletteGroups())
        {
            PaletteGroups.Add(new FlowPaletteGroupViewModel(group.Category, group.Types));
        }

        _switchingFlow = true;
        SelectedFlow = null;
        _switchingFlow = false;
        _canvasFlowId = null;
        CanvasState.LoadGraph(null);
        SelectedNodeInfo = null;
        SchemeFilePath = null;
        StatusText = "未加载方案，请使用「文件 → 加载方案」或点击「＋」新建流程";
    }

    private void ApplyLoadedFlows(IReadOnlyList<FlowSchemeFlow> flows)
    {
        Flows.Clear();
        foreach (var flow in flows)
        {
            Flows.Add(new FlowDocumentViewModel
            {
                Id = flow.Id,
                Name = flow.Name,
                Graph = flow.Graph.Clone(),
            });
        }

        _switchingFlow = true;
        SelectedFlow = Flows.FirstOrDefault();
        _switchingFlow = false;
        SwitchToFlow(SelectedFlow);
        RunFlowCommand.NotifyCanExecuteChanged();
        SaveFlowCommand.NotifyCanExecuteChanged();
        DeleteFlowCommand.NotifyCanExecuteChanged();
    }

    private IReadOnlyList<FlowStore.FlowStoreItem> ToStoreItems() =>
        Flows.Select(flow => new FlowStore.FlowStoreItem
        {
            Id = flow.Id,
            Name = flow.Name,
            DataJson = flow.Graph.ToJson(),
        }).ToList();

    public void CommitToRuntimeStore()
    {
        StoreCurrentFlowData();
        SyncRuntimeStore();
    }

    private void SyncRuntimeStore()
    {
        if (ReadOnly || Flows.Count == 0)
            return;

        FlowStore.SaveFlows(ToStoreItems());
    }

    /// <summary>打开流程编辑时，从运行时配置恢复已加载的方案（不自动弹文件选择）。</summary>
    public void TryLoadFromRuntimeStore()
    {
        var items = FlowSchemeFile.ReadStoreItems();
        if (items.Count == 0)
            return;

        var flows = items
            .Select(item => new FlowSchemeFlow
            {
                Id = item.Id,
                Name = item.Name,
                Graph = FlowGraph.Parse(item.DataJson ?? string.Empty) ?? FlowGraph.CreateEmpty(),
            })
            .ToList();

        ApplyLoadedFlows(flows);
        if (string.IsNullOrEmpty(SchemeFilePath))
            StatusText = $"已加载 {Flows.Count} 个流程";
    }

    private void SwitchToFlow(FlowDocumentViewModel? flow)
    {
        PersistCanvasToFlow(_canvasFlowId);
        if (flow == null)
        {
            _canvasFlowId = null;
            CanvasState.LoadGraph(null);
            SelectedNodeInfo = null;
            return;
        }

        _canvasFlowId = flow.Id;
        CanvasState.LoadGraph(flow.Graph);
        CanvasState.ResetRunStates();
        RefreshSelectedNodeInfo();
        StatusText = $"已切换到：{flow.Name}";
        RequestFitCanvas?.Invoke(this, EventArgs.Empty);
    }

    private void StoreCurrentFlowData() => PersistCanvasToFlow(_canvasFlowId);

    private void PersistCanvasToFlow(string? flowId)
    {
        if (string.IsNullOrEmpty(flowId))
            return;

        var flow = Flows.FirstOrDefault(item => item.Id == flowId);
        if (flow != null)
            flow.Graph = CanvasState.Graph.Clone();
    }

    private bool CanRunFlow() =>
        SelectedFlow != null && !_runner.IsFlowRunning(SelectedFlow.Id) && !ReadOnly;

    private bool CanSaveFlow() => !ReadOnly;

    private bool CanEdit() => !ReadOnly;

    private bool CanDeleteFlow() => !ReadOnly && SelectedFlow != null && Flows.Count > 1;

    private string CreateUniqueFlowName(string baseName)
    {
        if (Flows.All(flow => flow.Name != baseName))
            return baseName;

        for (var i = 2; i < 1000; i++)
        {
            var candidate = $"{baseName}{i}";
            if (Flows.All(flow => flow.Name != candidate))
                return candidate;
        }

        return $"{baseName}_{Guid.NewGuid():N}"[..16];
    }

    private void OnCanvasChanged()
    {
        RefreshSelectedNodeInfo();
        StoreCurrentFlowData();
    }

    private void OnConnectionRejected(string message) => StatusText = message;

    private void RefreshSelectedNodeInfo()
    {
        var selectedId = CanvasState.SelectedNodeIds.FirstOrDefault();
        if (string.IsNullOrEmpty(selectedId))
        {
            SelectedNodeInfo = null;
            return;
        }

        var node = CanvasState.FindNode(selectedId);
        if (node == null)
        {
            SelectedNodeInfo = null;
            return;
        }

        var incoming = CanvasState.Graph.Connections
            .Where(conn => conn.To == node.Id)
            .Select(conn => CanvasState.FindNode(conn.From)?.Title ?? conn.From)
            .ToList();
        var outgoing = CanvasState.Graph.Connections
            .Where(conn => conn.From == node.Id)
            .Select(conn =>
            {
                var title = CanvasState.FindNode(conn.To)?.Title ?? conn.To;
                return conn.BranchIndex >= 0 ? $"{title} (分支 {conn.BranchIndex + 1})" : title;
            })
            .ToList();

        CanvasState.RunStateByNodeId.TryGetValue(node.Id, out var runState);
        CanvasState.DurationMsByNodeId.TryGetValue(node.Id, out var durationMs);

        SelectedNodeInfo = new FlowNodeInfoViewModel
        {
            Id = node.Id,
            Title = node.Title,
            TypeName = FlowNodeTypeNames.GetName(node.NodeType),
            Hint = FlowNodeMetadata.GetHint(node.NodeType),
            Enabled = FlowNodeConfigDefaults.IsModuleEnabled(node.Config),
            IncomingText = incoming.Count == 0 ? "无" : string.Join("、", incoming),
            OutgoingText = outgoing.Count == 0 ? "无" : string.Join("、", outgoing),
            Inputs = FlowNodePortMap.BuildInputEntries(node, CanvasState.Graph),
            Outputs = FlowNodePortMap.BuildOutputEntries(node, CanvasState.Graph),
            RunStateText = FlowNodeRunStateNames.GetName(runState),
            RunStateBrush = new SolidColorBrush(Color.Parse(FlowNodeRunStateNames.GetColor(runState))),
            DurationText = durationMs >= 0 ? $"{durationMs} ms" : "--",
        };
    }

    private void OnFlowStarted(object? sender, FlowLifecycleEventArgs e)
    {
        if (SelectedFlow == null || e.FlowId != SelectedFlow.Id)
            return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            CanvasState.ResetRunStates();
            RunFlowCommand.NotifyCanExecuteChanged();
        });
    }

    private void OnFlowFinished(object? sender, FlowLifecycleEventArgs e)
    {
        if (SelectedFlow == null || e.FlowId != SelectedFlow.Id)
            return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            StatusText = e.Success ? $"流程「{SelectedFlow.Name}」运行完成" : $"流程「{SelectedFlow.Name}」运行失败";
            RunFlowCommand.NotifyCanExecuteChanged();
        });
    }

    private void OnNodeStarted(object? sender, FlowNodeStartedEventArgs e)
    {
        if (SelectedFlow == null || e.FlowId != SelectedFlow.Id)
            return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            CanvasState.SetRunState(e.NodeId, FlowNodeRunState.Running);
            RefreshSelectedNodeInfo();
        });
    }

    private void OnNodeFinished(object? sender, FlowNodeFinishedManagerEventArgs e)
    {
        if (SelectedFlow == null || e.FlowId != SelectedFlow.Id)
            return;

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            CanvasState.SetRunState(
                e.NodeId,
                e.Success ? FlowNodeRunState.Success : FlowNodeRunState.Error,
                e.DurationMs);
            RefreshSelectedNodeInfo();
        });
    }

    private void OnRunnerLog(object? sender, FlowLogEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => StatusText = e.Message);
    }
}

public sealed partial class FlowDocumentViewModel : ObservableObject
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public required FlowGraph Graph { get; set; }

    public string Display => $"{Name}（{Graph.Nodes.Count} 节点）";

    public void NotifyDisplayChanged() => OnPropertyChanged(nameof(Display));
}

public partial class FlowPaletteGroupViewModel : ObservableObject
{
    public FlowPaletteGroupViewModel(FlowNodeCategory category, IReadOnlyList<FlowNodeType> types)
    {
        Category = category;
        CategoryName = FlowNodeMetadata.GetCategoryName(category);
        AccentColor = FlowNodeMetadata.GetAccentColor(category);
        HeaderBackground = AccentColor + "22";
        Items = types.Select(type => new FlowPaletteItemViewModel(type)).ToList();
    }

    public FlowNodeCategory Category { get; }
    public string CategoryName { get; }
    public string AccentColor { get; }
    public string HeaderBackground { get; }
    public IReadOnlyList<FlowPaletteItemViewModel> Items { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;
}

public sealed class FlowPaletteItemViewModel
{
    public FlowPaletteItemViewModel(FlowNodeType type)
    {
        Type = type;
        Icon = FlowNodeMetadata.GetIcon(type);
        Name = FlowNodeTypeNames.GetName(type);
        Display = $"{Icon} {Name}";
        Hint = FlowNodeMetadata.GetHint(type);
        AccentColor = FlowNodeMetadata.GetTypeColor(type);
        ItemBackground = AccentColor + "18";
    }

    public FlowNodeType Type { get; }
    public string Icon { get; }
    public string Name { get; }
    public string Display { get; }
    public string Hint { get; }
    public string AccentColor { get; }
    public string ItemBackground { get; }
}

public sealed class FlowNodeInfoViewModel
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string TypeName { get; init; }
    public required string Hint { get; init; }
    public required bool Enabled { get; init; }
    public required string IncomingText { get; init; }
    public required string OutgoingText { get; init; }
    public required IReadOnlyList<FlowPortEntry> Inputs { get; init; }
    public required IReadOnlyList<FlowPortEntry> Outputs { get; init; }
    public required string RunStateText { get; init; }
    public required IBrush RunStateBrush { get; init; }
    public required string DurationText { get; init; }
}
