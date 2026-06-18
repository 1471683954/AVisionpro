namespace AVisionPro.App.FlowEditor;

using Avalonia;
using AVisionPro.Core.Flow;

public static class FlowEditorDragFormats
{
    public const string NodeType = "AVisionPro.FlowNodeType";
}

public sealed class FlowNodeDropEventArgs : EventArgs
{
    public FlowNodeDropEventArgs(FlowNodeType nodeType, Point scenePosition)
    {
        NodeType = nodeType;
        ScenePosition = scenePosition;
    }

    public FlowNodeType NodeType { get; }
    public Point ScenePosition { get; }
}

public enum FlowCanvasContextKind
{
    Node,
    Connection,
    Canvas,
}

public sealed class FlowCanvasContextRequestEventArgs : EventArgs
{
    public required FlowCanvasContextKind Kind { get; init; }
    public FlowGraphNode? Node { get; init; }
    public FlowGraphConnection? Connection { get; init; }
    public required Point ScreenPosition { get; init; }
}

public sealed class FlowNodeDoubleClickEventArgs : EventArgs
{
    public FlowNodeDoubleClickEventArgs(FlowGraphNode node) => Node = node;

    public FlowGraphNode Node { get; }
}
