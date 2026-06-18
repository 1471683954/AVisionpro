using System.Text.Json;
using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;

namespace AVisionPro.Flow;

public sealed class FlowGraphBuildResult
{
    public Dictionary<string, RuntimeFlowNode> Nodes { get; init; } = new();
    public Dictionary<string, List<string>> Predecessors { get; init; } = new();
    public bool HasCycle { get; init; }
    public bool Success => Nodes.Count > 0 && !HasCycle;
}

/// <summary>将流程 JSON 构建为运行时图（对应 Qt FlowRunner::loadFlowGraphFromData）。</summary>
public static class FlowGraphBuilder
{
    public static FlowGraphBuildResult BuildFromJson(string? json)
    {
        var result = new FlowGraphBuildResult();
        if (string.IsNullOrWhiteSpace(json))
            return result;

        using var doc = JsonDocument.Parse(json);
        return BuildFromRoot(doc.RootElement, result);
    }

    public static FlowGraphBuildResult BuildFromGraph(FlowGraph graph)
    {
        var result = new FlowGraphBuildResult();
        if (graph.Nodes.Count == 0)
            return result;

        var nodePosY = new Dictionary<string, double>();
        var legacySkipIds = new HashSet<string>();

        foreach (var src in graph.Nodes)
        {
            if (src.NodeType is FlowNodeType.Start or FlowNodeType.End or FlowNodeType.Condition)
            {
                if (!string.IsNullOrEmpty(src.Id))
                    legacySkipIds.Add(src.Id);
                continue;
            }

            if (string.IsNullOrEmpty(src.Id))
                continue;

            var node = new RuntimeFlowNode
            {
                Id = src.Id,
                Type = src.NodeType,
                Title = src.Title,
                Config = JsonNode.Parse(src.Config.GetRawText()) ?? new JsonObject(),
                PosY = src.Y,
            };
            result.Nodes[src.Id] = node;
            nodePosY[src.Id] = src.Y;
        }

        BuildConnections(graph.Connections, legacySkipIds, nodePosY, result);
        return WithCycleCheck(result);
    }

    private static FlowGraphBuildResult BuildFromRoot(JsonElement root, FlowGraphBuildResult result)
    {
        if (!root.TryGetProperty("nodes", out var nodeArray) || nodeArray.ValueKind != JsonValueKind.Array)
            return result;

        var nodePosY = new Dictionary<string, double>();
        var legacySkipIds = new HashSet<string>();

        foreach (var value in nodeArray.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Object)
                continue;

            var typeInt = value.TryGetProperty("type", out var typeEl) ? typeEl.GetInt32() : 0;
            var type = Enum.IsDefined(typeof(FlowNodeType), typeInt)
                ? (FlowNodeType)typeInt
                : FlowNodeType.Delay;

            if (type is FlowNodeType.Start or FlowNodeType.End or FlowNodeType.Condition)
            {
                if (value.TryGetProperty("id", out var skipId))
                {
                    var id = skipId.GetString();
                    if (!string.IsNullOrEmpty(id))
                        legacySkipIds.Add(id);
                }

                continue;
            }

            var nodeId = value.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (string.IsNullOrEmpty(nodeId))
                continue;

            var node = new RuntimeFlowNode
            {
                Id = nodeId,
                Type = type,
                Title = value.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? string.Empty : string.Empty,
                Config = value.TryGetProperty("config", out var configEl)
                    ? JsonNode.Parse(configEl.GetRawText()) ?? new JsonObject()
                    : new JsonObject(),
                PosY = value.TryGetProperty("y", out var yEl) ? yEl.GetDouble() : 0,
            };
            result.Nodes[nodeId] = node;
            nodePosY[nodeId] = node.PosY;
        }

        if (root.TryGetProperty("connections", out var connArray) && connArray.ValueKind == JsonValueKind.Array)
            BuildConnectionsFromJson(connArray, legacySkipIds, nodePosY, result);

        return WithCycleCheck(result);
    }

    private static void BuildConnectionsFromJson(
        JsonElement connArray,
        HashSet<string> legacySkipIds,
        Dictionary<string, double> nodePosY,
        FlowGraphBuildResult result)
    {
        var pending = new List<PendingConn>();
        foreach (var value in connArray.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Object)
                continue;

            var from = value.TryGetProperty("from", out var fromEl) ? fromEl.GetString() : null;
            var to = value.TryGetProperty("to", out var toEl) ? toEl.GetString() : null;
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
                continue;
            if (legacySkipIds.Contains(from) || legacySkipIds.Contains(to))
                continue;
            if (!result.Nodes.ContainsKey(from) || !result.Nodes.ContainsKey(to))
                continue;

            var branchIndex = value.TryGetProperty("branchIndex", out var biEl) ? biEl.GetInt32() : -1;
            pending.Add(new PendingConn(from, to, nodePosY.GetValueOrDefault(to), branchIndex));
        }

        ApplyConnections(pending, result);
    }

    private static void BuildConnections(
        List<FlowGraphConnection> connections,
        HashSet<string> legacySkipIds,
        Dictionary<string, double> nodePosY,
        FlowGraphBuildResult result)
    {
        var pending = connections
            .Where(c => !legacySkipIds.Contains(c.From) && !legacySkipIds.Contains(c.To))
            .Where(c => result.Nodes.ContainsKey(c.From) && result.Nodes.ContainsKey(c.To))
            .Select(c => new PendingConn(c.From, c.To, nodePosY.GetValueOrDefault(c.To), c.BranchIndex))
            .ToList();

        ApplyConnections(pending, result);
    }

    private static void ApplyConnections(List<PendingConn> pending, FlowGraphBuildResult result)
    {
        pending.Sort((a, b) => a.ToY.CompareTo(b.ToY));

        var branchAutoIndex = new Dictionary<string, int>();

        foreach (var conn in pending)
        {
            var fromNode = result.Nodes[conn.From];
            if (!result.Predecessors.TryGetValue(conn.To, out var preds))
            {
                preds = [];
                result.Predecessors[conn.To] = preds;
            }

            if (!preds.Contains(conn.From))
                preds.Add(conn.From);

            if (fromNode.Type == FlowNodeType.Branch)
            {
                var branchIndex = conn.BranchIndex;
                if (branchIndex < 0)
                    branchIndex = branchAutoIndex.GetValueOrDefault(conn.From, 0);
                branchAutoIndex[conn.From] = branchIndex + 1;
                fromNode.BranchNext[branchIndex] = conn.To;
                continue;
            }

            if (!fromNode.NextIds.Contains(conn.To))
                fromNode.NextIds.Add(conn.To);
        }

        foreach (var node in result.Nodes.Values)
        {
            if (node.Type == FlowNodeType.Branch)
                node.NextIds.Clear();
        }

        foreach (var node in result.Nodes.Values.Where(n => n.Type == FlowNodeType.Branch))
            NormalizeLegacyBranchNext(node);
    }

    private static void NormalizeLegacyBranchNext(RuntimeFlowNode node)
    {
        if (node.Config is not JsonObject config)
            return;

        var branches = config["branches"] as JsonArray;
        var rowCount = branches?.Count ?? 0;
        if (rowCount <= 0 || node.BranchNext.Count == 0)
            return;

        var keys = node.BranchNext.Keys.OrderBy(k => k).ToList();
        if (keys.First() != 1 || keys.Last() != rowCount || keys.Count != rowCount)
            return;

        for (var i = 0; i < keys.Count; i++)
        {
            if (keys[i] != i + 1)
                return;
        }

        var fixedMap = new Dictionary<int, string>();
        foreach (var key in keys)
            fixedMap[key - 1] = node.BranchNext[key];
        node.BranchNext = fixedMap;
    }

    private static FlowGraphBuildResult WithCycleCheck(FlowGraphBuildResult result)
    {
        if (result.Nodes.Count == 0)
            return result;

        var edges = new List<(string From, string To)>();
        foreach (var node in result.Nodes.Values)
        {
            foreach (var nextId in node.NextIds)
                edges.Add((node.Id, nextId));
            foreach (var nextId in node.BranchNext.Values)
                edges.Add((node.Id, nextId));
        }

        var hasCycle = FlowGraphCycleDetector.HasCycle(result.Nodes.Keys, edges);
        return new FlowGraphBuildResult
        {
            Nodes = result.Nodes,
            Predecessors = result.Predecessors,
            HasCycle = hasCycle,
        };
    }

    private readonly record struct PendingConn(string From, string To, double ToY, int BranchIndex);
}
