namespace AVisionPro.App.ViewModels;

public sealed class FlowListItemViewModel
{
    public FlowListItemViewModel(string id, string name, int nodeCount)
    {
        Id = id;
        Name = name;
        NodeCount = nodeCount;
    }

    public string Id { get; }
    public string Name { get; }
    public int NodeCount { get; }

    public string Display => $"{Name}（{NodeCount} 节点）";
}
