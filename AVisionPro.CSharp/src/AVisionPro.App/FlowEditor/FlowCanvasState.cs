using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;
using AVisionPro.Scripting;

namespace AVisionPro.App.FlowEditor;

public sealed class FlowCanvasState
{
    public FlowGraph Graph { get; set; } = FlowGraph.CreateEmpty();
    public HashSet<string> SelectedNodeIds { get; } = [];
    public string? SelectedConnectionFrom { get; private set; }
    public string? SelectedConnectionTo { get; private set; }
    public string? PendingConnectionFromId { get; set; }
    public Dictionary<string, FlowNodeRunState> RunStateByNodeId { get; } = new();
    public Dictionary<string, long> DurationMsByNodeId { get; } = new();
    public bool ReadOnly { get; set; }
    public bool SnapToGrid { get; set; } = true;
    public double Zoom { get; set; } = 1.0;
    public double PanX { get; set; }
    public double PanY { get; set; }

    public event Action? Changed;
    public event Action<string>? ConnectionRejected;

    public void NotifyChanged() => Changed?.Invoke();

    public void LoadGraph(FlowGraph? graph)
    {
        Graph = graph?.Clone() ?? FlowGraph.CreateEmpty();
        SelectedNodeIds.Clear();
        SelectedConnectionFrom = null;
        SelectedConnectionTo = null;
        PendingConnectionFromId = null;
        RunStateByNodeId.Clear();
        DurationMsByNodeId.Clear();
        FilterLegacyNodes();
        FlowReadPlcConfig.SyncAllNodeOutputs(Graph);
        NotifyChanged();
    }

    public string ExportJson() => Graph.ToJson();

    public FlowGraphNode? FindNode(string id) =>
        Graph.Nodes.FirstOrDefault(node => node.Id == id);

    public IReadOnlyList<FlowGraphNode> PredecessorNodes(string nodeId)
    {
        var result = new List<FlowGraphNode>();
        if (string.IsNullOrEmpty(nodeId))
            return result;

        var visited = new HashSet<string>();
        var queue = new Queue<string>(
            Graph.Connections.Where(conn => conn.To == nodeId).Select(conn => conn.From));

        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            if (!visited.Add(currentId))
                continue;

            var node = FindNode(currentId);
            if (node != null)
                result.Add(node);

            foreach (var predId in Graph.Connections.Where(conn => conn.To == currentId).Select(conn => conn.From))
                queue.Enqueue(predId);
        }

        return result;
    }

    public bool UpdateNode(string nodeId, string title, JsonElement config)
    {
        if (ReadOnly || string.IsNullOrWhiteSpace(title))
            return false;

        var node = FindNode(nodeId);
        if (node == null)
            return false;

        node.Title = title.Trim();
        node.Config = config;
        NotifyChanged();
        return true;
    }

    public void ClearSelection()
    {
        SelectedNodeIds.Clear();
        ClearConnectionSelection();
        NotifyChanged();
    }

    public bool HasSelectedConnection =>
        !string.IsNullOrEmpty(SelectedConnectionFrom) && !string.IsNullOrEmpty(SelectedConnectionTo);

    public bool IsConnectionSelected(FlowGraphConnection connection) =>
        HasSelectedConnection
        && connection.From == SelectedConnectionFrom
        && connection.To == SelectedConnectionTo;

    public void SelectConnection(string from, string to)
    {
        SelectedConnectionFrom = from;
        SelectedConnectionTo = to;
        SelectedNodeIds.Clear();
        NotifyChanged();
    }

    private void ClearConnectionSelection()
    {
        SelectedConnectionFrom = null;
        SelectedConnectionTo = null;
    }

    public void SelectNode(string id, bool append = false)
    {
        ClearConnectionSelection();
        if (!append)
            SelectedNodeIds.Clear();
        SelectedNodeIds.Add(id);
        NotifyChanged();
    }

    public void ToggleSelection(string id)
    {
        ClearConnectionSelection();
        if (!SelectedNodeIds.Add(id))
            SelectedNodeIds.Remove(id);
        NotifyChanged();
    }

    public FlowGraphNode AddNode(FlowNodeType type, double centerX, double centerY)
    {
        var node = new FlowGraphNode
        {
            Id = Guid.NewGuid().ToString("N"),
            Type = (int)type,
            Title = FlowNodeTypeNames.GetName(type),
            X = centerX - FlowNodeMetadata.NodeWidth / 2,
            Y = centerY - FlowNodeMetadata.NodeHeight / 2,
            Config = FlowNodeConfigDefaults.CreateDefaultConfig(type),
        };
        var configObj = JsonNode.Parse(node.Config.GetRawText())!.AsObject();
        if (type == FlowNodeType.CSharpScript)
            FlowScriptConfig.ApplyNewNodeDefaults(configObj);
        FlowNodeOutputCollection.EnsureDefaultOutputs(configObj, type);
        FlowNodeOutputCollection.SyncOutputTypesFromTemplate(configObj, type);
        node.Config = JsonSerializer.SerializeToElement(configObj);
        if (SnapToGrid)
            SnapNode(node);
        Graph.Nodes.Add(node);
        NotifyChanged();
        return node;
    }

    public void DeleteSelected()
    {
        if (HasSelectedConnection)
        {
            DeleteConnection(SelectedConnectionFrom!, SelectedConnectionTo!);
            return;
        }

        if (SelectedNodeIds.Count == 0)
            return;

        DeleteNodes(SelectedNodeIds);
    }

    public void DeleteNode(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId))
            return;

        DeleteNodes([nodeId]);
    }

    public bool RenameNode(string nodeId, string title)
    {
        if (ReadOnly || string.IsNullOrWhiteSpace(title))
            return false;

        var node = FindNode(nodeId);
        if (node == null)
            return false;

        node.Title = title.Trim();
        NotifyChanged();
        return true;
    }

    public void DeleteConnection(string fromId, string toId)
    {
        if (ReadOnly)
            return;

        Graph.Connections.RemoveAll(conn => conn.From == fromId && conn.To == toId);
        if (SelectedConnectionFrom == fromId && SelectedConnectionTo == toId)
            ClearConnectionSelection();
        NotifyChanged();
    }

    private void DeleteNodes(IEnumerable<string> nodeIds)
    {
        if (ReadOnly)
            return;

        var ids = nodeIds.ToHashSet();
        if (ids.Count == 0)
            return;

        Graph.Nodes.RemoveAll(node => ids.Contains(node.Id));
        Graph.Connections.RemoveAll(conn => ids.Contains(conn.From) || ids.Contains(conn.To));
        SelectedNodeIds.RemoveWhere(id => ids.Contains(id));
        if (PendingConnectionFromId != null && ids.Contains(PendingConnectionFromId))
            PendingConnectionFromId = null;
        NotifyChanged();
    }

    public void SetModulesEnabled(IEnumerable<string> nodeIds, bool enabled)
    {
        if (ReadOnly)
            return;

        var changed = false;
        foreach (var id in nodeIds)
        {
            var node = FindNode(id);
            if (node == null)
                continue;

            node.Config = FlowNodeConfigDefaults.WithModuleEnabled(node.Config, enabled);
            changed = true;
        }

        if (changed)
            NotifyChanged();
    }

    public void MoveNodes(IReadOnlyDictionary<string, Point> startPositions, double dx, double dy)
    {
        if (ReadOnly)
            return;

        foreach (var (id, start) in startPositions)
        {
            var node = FindNode(id);
            if (node == null)
                continue;

            node.X = start.X + dx;
            node.Y = start.Y + dy;
            if (SnapToGrid)
                SnapNode(node);
        }

        NotifyChanged();
    }

    public void SelectNodesInSceneRect(Rect sceneRect, bool append = false)
    {
        ClearConnectionSelection();
        if (!append)
            SelectedNodeIds.Clear();

        foreach (var node in Graph.Nodes)
        {
            var nodeRect = new Rect(node.X, node.Y, FlowNodeMetadata.NodeWidth, FlowNodeMetadata.NodeHeight);
            if (sceneRect.Intersects(nodeRect))
                SelectedNodeIds.Add(node.Id);
        }

        NotifyChanged();
    }

    public void RestoreSelection(IEnumerable<string> nodeIds)
    {
        ClearConnectionSelection();
        SelectedNodeIds.Clear();
        foreach (var id in nodeIds)
            SelectedNodeIds.Add(id);
        NotifyChanged();
    }

    public void MoveNode(string id, double x, double y)
    {
        var node = FindNode(id);
        if (node == null)
            return;
        node.X = x;
        node.Y = y;
        if (SnapToGrid)
            SnapNode(node);
        NotifyChanged();
    }

    public bool TryCreateConnection(string fromId, string toId)
    {
        if (ReadOnly || fromId == toId)
            return false;

        var from = FindNode(fromId);
        var to = FindNode(toId);
        if (from == null || to == null)
            return false;

        var fromType = from.NodeType;
        var isBranch = fromType == FlowNodeType.Branch;

        if (Graph.Connections.Any(conn => conn.From == fromId && conn.To == toId))
            return false;

        var nodeIds = Graph.Nodes.Select(node => node.Id).ToList();
        var existingEdges = Graph.Connections.Select(conn => (conn.From, conn.To));
        if (FlowGraphCycleDetector.WouldCreateCycle(nodeIds, existingEdges, fromId, toId))
        {
            ConnectionRejected?.Invoke("连线会形成环路，已拒绝");
            return false;
        }

        var branchIndex = -1;
        if (isBranch)
        {
            branchIndex = NextAvailableBranchIndex(fromId);
            if (branchIndex < 0)
            {
                ConnectionRejected?.Invoke("分支条件行数已达上限");
                return false;
            }
        }

        Graph.Connections.Add(new FlowGraphConnection
        {
            From = fromId,
            To = toId,
            BranchIndex = branchIndex,
        });
        if (isBranch)
        {
            EnsureBranchRowCount(fromId, branchIndex + 1);
            AlignBranchConnections(fromId);
        }

        PendingConnectionFromId = null;
        NotifyChanged();
        return true;
    }

    public void CancelPendingConnection()
    {
        PendingConnectionFromId = null;
        NotifyChanged();
    }

    public void StartConnection(string fromId)
    {
        if (ReadOnly)
            return;
        PendingConnectionFromId = PendingConnectionFromId == fromId ? null : fromId;
        NotifyChanged();
    }

    public void ResetRunStates()
    {
        RunStateByNodeId.Clear();
        DurationMsByNodeId.Clear();
        NotifyChanged();
    }

    public void SetRunState(string nodeId, FlowNodeRunState state, long durationMs = -1)
    {
        RunStateByNodeId[nodeId] = state;
        if (durationMs >= 0)
            DurationMsByNodeId[nodeId] = durationMs;
        NotifyChanged();
    }

    public string? GetBranchConnectionTarget(string branchNodeId, int rowIndex) =>
        Graph.Connections
            .FirstOrDefault(conn => conn.From == branchNodeId && conn.BranchIndex == rowIndex)
            ?.To;

    public IReadOnlyList<string> GetBranchConnectionTargets(string branchNodeId) =>
        Graph.Connections
            .Where(conn => conn.From == branchNodeId && conn.BranchIndex >= 0)
            .Select(conn => conn.To)
            .Distinct()
            .ToList();

    public void EnsureBranchRowCount(string branchNodeId, int minRows)
    {
        var node = FindNode(branchNodeId);
        if (node == null || node.NodeType != FlowNodeType.Branch || minRows <= 0)
            return;

        var config = ParseConfig(node.Config);
        var branches = config["branches"] as JsonArray ?? new JsonArray();
        var before = branches.Count;
        while (branches.Count < minRows)
            branches.Add(FlowNodeConfigDefaults.CreateBranchEntry($"分支{branches.Count + 1}"));

        if (branches.Count == before)
            return;

        config["branches"] = branches;
        node.Config = JsonSerializer.SerializeToElement(config);
        NotifyChanged();
    }

    public void AlignBranchConnections(string branchNodeId)
    {
        var maxIndex = Graph.Connections
            .Where(conn => conn.From == branchNodeId && conn.BranchIndex >= 0)
            .Select(conn => conn.BranchIndex)
            .DefaultIfEmpty(-1)
            .Max();
        if (maxIndex >= 0)
            EnsureBranchRowCount(branchNodeId, maxIndex + 1);
    }

    public void RemoveBranchConnectionAt(string branchNodeId, int rowIndex)
    {
        if (ReadOnly)
            return;

        Graph.Connections.RemoveAll(conn => conn.From == branchNodeId && conn.BranchIndex == rowIndex);
        NotifyChanged();
    }

    public bool SetBranchConnectionAt(string branchNodeId, int rowIndex, string toNodeId, out string? error)
    {
        error = null;
        if (ReadOnly)
            return false;

        var branchNode = FindNode(branchNodeId);
        var toNode = FindNode(toNodeId);
        if (branchNode == null || toNode == null || branchNode.NodeType != FlowNodeType.Branch || rowIndex < 0)
        {
            error = "分支连线目标无效";
            return false;
        }

        if (branchNodeId == toNodeId)
        {
            error = "不能连接到自身";
            return false;
        }

        Graph.Connections.RemoveAll(conn => conn.From == branchNodeId && conn.BranchIndex == rowIndex);

        var nodeIds = Graph.Nodes.Select(node => node.Id).ToList();
        var existingEdges = Graph.Connections.Select(conn => (conn.From, conn.To));
        if (FlowGraphCycleDetector.WouldCreateCycle(nodeIds, existingEdges, branchNodeId, toNodeId))
        {
            error = "连线会形成环路，已拒绝";
            return false;
        }

        Graph.Connections.Add(new FlowGraphConnection
        {
            From = branchNodeId,
            To = toNodeId,
            BranchIndex = rowIndex,
        });
        EnsureBranchRowCount(branchNodeId, rowIndex + 1);
        NotifyChanged();
        return true;
    }

    public void TrimBranchConnectionsToRowCount(string branchNodeId, int rowCount)
    {
        if (ReadOnly || rowCount < 0)
            return;

        if (Graph.Connections.RemoveAll(conn => conn.From == branchNodeId && conn.BranchIndex >= rowCount) > 0)
            NotifyChanged();
    }

    public void RemoveBranchRow(string branchNodeId, int rowIndex)
    {
        if (ReadOnly || rowIndex < 0)
            return;

        RemoveBranchConnectionAt(branchNodeId, rowIndex);
        foreach (var conn in Graph.Connections.Where(conn => conn.From == branchNodeId && conn.BranchIndex > rowIndex))
            conn.BranchIndex--;

        var node = FindNode(branchNodeId);
        if (node != null)
        {
            var config = ParseConfig(node.Config);
            if (config["branches"] is JsonArray branches && rowIndex < branches.Count)
            {
                branches.RemoveAt(rowIndex);
                config["branches"] = branches;
                node.Config = JsonSerializer.SerializeToElement(config);
            }
        }

        NotifyChanged();
    }

    public void ApplyBranchSettings(string branchNodeId, JsonObject config)
    {
        var node = FindNode(branchNodeId);
        if (node == null || node.NodeType != FlowNodeType.Branch)
            return;

        node.Config = JsonSerializer.SerializeToElement(config);
        if (config["branches"] is JsonArray branches)
            TrimBranchConnectionsToRowCount(branchNodeId, branches.Count);
        AlignBranchConnections(branchNodeId);
        NotifyChanged();
    }

    private int NextAvailableBranchIndex(string fromId)
    {
        var node = FindNode(fromId);
        if (node == null || node.NodeType != FlowNodeType.Branch)
            return -1;

        var rowCount = Math.Max(1, GetBranchRowCount(node));
        var used = Graph.Connections
            .Where(conn => conn.From == fromId && conn.BranchIndex >= 0)
            .Select(conn => conn.BranchIndex)
            .ToHashSet();

        for (var i = 0; i < rowCount; i++)
        {
            if (!used.Contains(i))
                return i;
        }

        if (rowCount >= 32)
            return -1;

        EnsureBranchRowCount(fromId, rowCount + 1);
        return rowCount;
    }

    private static int GetBranchRowCount(FlowGraphNode node)
    {
        if (node.Config.ValueKind != JsonValueKind.Object)
            return 1;
        if (!node.Config.TryGetProperty("branches", out var branches) || branches.ValueKind != JsonValueKind.Array)
            return 1;
        return Math.Max(1, branches.GetArrayLength());
    }

    private static JsonObject ParseConfig(JsonElement config) =>
        config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(config.GetRawText())!.AsObject()
            : new JsonObject();

    private static void SnapNode(FlowGraphNode node)
    {
        var grid = FlowNodeMetadata.GridSize;
        node.X = Math.Round(node.X / grid) * grid;
        node.Y = Math.Round(node.Y / grid) * grid;
    }

    private void FilterLegacyNodes()
    {
        var legacyIds = Graph.Nodes
            .Where(node => FlowNodeMetadata.IsLegacyType(node.NodeType))
            .Select(node => node.Id)
            .ToHashSet();
        if (legacyIds.Count == 0)
            return;

        Graph.Nodes.RemoveAll(node => legacyIds.Contains(node.Id));
        Graph.Connections.RemoveAll(conn => legacyIds.Contains(conn.From) || legacyIds.Contains(conn.To));
    }
}
