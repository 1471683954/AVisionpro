using AVisionPro.Flow;

namespace AVisionPro.App.Views;

public sealed class FlowVariableLinkTreeItem
{
    public string Title { get; init; } = string.Empty;
    public IList<FlowVariableLinkTreeItem> Children { get; } = [];
    public bool IsSelectable { get; init; }
    public FlowInputBindMode BindMode { get; init; }
    public string SourceNodeId { get; init; } = string.Empty;
    public string OutputKey { get; init; } = string.Empty;
    public string GlobalVarId { get; init; } = string.Empty;
    public string DisplayText { get; init; } = string.Empty;
}
