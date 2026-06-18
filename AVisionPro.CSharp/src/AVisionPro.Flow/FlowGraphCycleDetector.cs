namespace AVisionPro.Flow;

/// <summary>检测流程图是否存在有向环。</summary>
public static class FlowGraphCycleDetector
{
    public static bool HasCycle(IReadOnlyCollection<string> nodeIds, IEnumerable<(string From, string To)> edges)
    {
        if (nodeIds.Count == 0)
            return false;

        var indegree = nodeIds.ToDictionary(id => id, _ => 0);
        var adjacency = nodeIds.ToDictionary(id => id, _ => new List<string>());

        foreach (var (from, to) in edges)
        {
            if (!indegree.ContainsKey(from) || !indegree.ContainsKey(to))
                continue;
            if (from == to)
                return true;

            adjacency[from].Add(to);
            indegree[to]++;
        }

        var queue = new Queue<string>(indegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        var visited = 0;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            visited++;
            foreach (var next in adjacency[current])
            {
                indegree[next]--;
                if (indegree[next] == 0)
                    queue.Enqueue(next);
            }
        }

        return visited != nodeIds.Count;
    }

    public static bool WouldCreateCycle(
        IReadOnlyCollection<string> nodeIds,
        IEnumerable<(string From, string To)> existingEdges,
        string newFrom,
        string newTo) =>
        HasCycle(nodeIds, existingEdges.Append((newFrom, newTo)));
}
