using System.Text.Json.Nodes;
using AVisionPro.Core.Flow;

namespace AVisionPro.Flow;

/// <summary>运行时流程图节点（对应 Qt FlowGraphNode）。</summary>
public sealed class RuntimeFlowNode
{
    public string Id { get; set; } = string.Empty;
    public FlowNodeType Type { get; set; } = FlowNodeType.Delay;
    public string Title { get; set; } = string.Empty;
    public JsonNode Config { get; set; } = new JsonObject();
    public double PosY { get; set; }
    public List<string> NextIds { get; set; } = [];
    public Dictionary<int, string> BranchNext { get; set; } = new();
}

public sealed class BranchMatchResult
{
    public bool Matched { get; set; }
    public int BranchIndex { get; set; } = -1;
    public string BranchName { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string FlowId { get; set; } = string.Empty;
}

public sealed class SavedFlowState
{
    public string FlowId { get; set; } = string.Empty;
    public string FlowName { get; set; } = string.Empty;
    public Dictionary<string, RuntimeFlowNode> Nodes { get; set; } = new();
    public Dictionary<string, object?> Context { get; set; } = new();
    public string ResumeNodeId { get; set; } = string.Empty;
    public string PausedNodeId { get; set; } = string.Empty;
    public Dictionary<string, List<string>> Predecessors { get; set; } = new();
    public Dictionary<string, int> RequiredPredCount { get; set; } = new();
    public Dictionary<string, int> CompletedPredCount { get; set; } = new();
    public HashSet<string> ScheduledOrFinished { get; set; } = new();
    public List<string> ReadyQueue { get; set; } = [];
    public HashSet<string> ActiveNodeIds { get; set; } = new();
    public Dictionary<string, string> BranchTakenTargetByNode { get; set; } = new();
}
