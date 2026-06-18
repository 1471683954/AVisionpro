using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

/// <summary>流程画布右下角鸟瞰缩略图，显示全局节点与当前视口范围。</summary>
public sealed class FlowCanvasMinimapControl : Control
{
    public static readonly StyledProperty<FlowCanvasState?> CanvasStateProperty =
        AvaloniaProperty.Register<FlowCanvasMinimapControl, FlowCanvasState?>(nameof(CanvasState));

    public static readonly StyledProperty<FlowCanvasControl?> CanvasTargetProperty =
        AvaloniaProperty.Register<FlowCanvasMinimapControl, FlowCanvasControl?>(nameof(CanvasTarget));

    private FlowCanvasState? _subscribedState;
    private bool _draggingViewport;

    static FlowCanvasMinimapControl()
    {
        ClipToBoundsProperty.OverrideDefaultValue<FlowCanvasMinimapControl>(true);
        FocusableProperty.OverrideDefaultValue<FlowCanvasMinimapControl>(true);
    }

    public FlowCanvasMinimapControl()
    {
        Width = 200;
        Height = 140;
        CanvasStateProperty.Changed.AddClassHandler<FlowCanvasMinimapControl>((control, _) => control.OnCanvasStateChanged());
    }

    public FlowCanvasState? CanvasState
    {
        get => GetValue(CanvasStateProperty);
        set => SetValue(CanvasStateProperty, value);
    }

    public FlowCanvasControl? CanvasTarget
    {
        get => GetValue(CanvasTargetProperty);
        set => SetValue(CanvasTargetProperty, value);
    }

    public void Attach(FlowCanvasControl canvas)
    {
        if (CanvasTarget != null)
        {
            CanvasTarget.ZoomChanged -= OnCanvasViewportChanged;
            CanvasTarget.LayoutUpdated -= OnCanvasViewportChanged;
        }

        CanvasTarget = canvas;
        canvas.ZoomChanged += OnCanvasViewportChanged;
        canvas.LayoutUpdated += OnCanvasViewportChanged;
        CanvasState = canvas.CanvasState;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeState();
        if (CanvasTarget != null)
        {
            CanvasTarget.ZoomChanged -= OnCanvasViewportChanged;
            CanvasTarget.LayoutUpdated -= OnCanvasViewportChanged;
        }

        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        var state = CanvasState;
        var mapRect = new Rect(Bounds.Size);
        if (mapRect.Width <= 0 || mapRect.Height <= 0)
            return;

        context.DrawRectangle(Brush.Parse("#101820"), null, mapRect, 4, 4);
        context.DrawRectangle(null, new Pen(Brush.Parse("#3d5166"), 1), mapRect, 4, 4);

        if (state == null || state.Graph.Nodes.Count == 0)
        {
            DrawCenteredHint(context, mapRect, "暂无模块");
            return;
        }

        var contentBounds = GetContentBounds(state);
        var transform = CreateTransform(mapRect, contentBounds, out var scale);

        DrawMiniConnections(context, state, transform);
        DrawMiniNodes(context, state, transform);
        DrawViewportRect(context, state, mapRect, transform, scale);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (CanvasState == null || CanvasTarget == null)
            return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        Focus();
        _draggingViewport = true;
        PanToMinimapPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_draggingViewport || CanvasState == null || CanvasTarget == null)
            return;

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            PanToMinimapPoint(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _draggingViewport = false;
    }

    private void OnCanvasStateChanged()
    {
        UnsubscribeState();
        _subscribedState = CanvasState;
        if (_subscribedState != null)
            _subscribedState.Changed += OnStateChanged;
        InvalidateVisual();
    }

    private void UnsubscribeState()
    {
        if (_subscribedState != null)
            _subscribedState.Changed -= OnStateChanged;
        _subscribedState = null;
    }

    private void OnStateChanged() => InvalidateVisual();

    private void OnCanvasViewportChanged(object? sender, EventArgs e) => InvalidateVisual();

    private void PanToMinimapPoint(Point minimapPoint)
    {
        var state = CanvasState;
        var canvas = CanvasTarget;
        if (state == null || canvas == null || canvas.Bounds.Width <= 0 || canvas.Bounds.Height <= 0)
            return;

        var mapRect = new Rect(Bounds.Size);
        var contentBounds = GetContentBounds(state);
        var transform = CreateTransform(mapRect, contentBounds, out _);
        var scene = MinimapToScene(minimapPoint, transform);

        state.PanX = canvas.Bounds.Width / 2 - scene.X * state.Zoom;
        state.PanY = canvas.Bounds.Height / 2 - scene.Y * state.Zoom;
        state.NotifyChanged();
        InvalidateVisual();
    }

    private static Rect GetContentBounds(FlowCanvasState state)
    {
        if (state.Graph.Nodes.Count == 0)
            return new Rect(0, 0, 400, 300);

        var minX = state.Graph.Nodes.Min(node => node.X);
        var minY = state.Graph.Nodes.Min(node => node.Y);
        var maxX = state.Graph.Nodes.Max(node => node.X + FlowNodeMetadata.NodeWidth);
        var maxY = state.Graph.Nodes.Max(node => node.Y + FlowNodeMetadata.NodeHeight);
        return InflateRect(new Rect(minX, minY, maxX - minX, maxY - minY), 48);
    }

    private static Rect InflateRect(Rect rect, double amount) =>
        new(rect.X - amount, rect.Y - amount, rect.Width + amount * 2, rect.Height + amount * 2);

    private static MinimapTransform CreateTransform(Rect mapRect, Rect contentBounds, out double scale)
    {
        const double padding = 8;
        var availableW = Math.Max(1, mapRect.Width - padding * 2);
        var availableH = Math.Max(1, mapRect.Height - padding * 2);
        scale = Math.Min(availableW / contentBounds.Width, availableH / contentBounds.Height);
        var offsetX = padding - contentBounds.X * scale;
        var offsetY = padding - contentBounds.Y * scale;
        return new MinimapTransform(scale, offsetX, offsetY);
    }

    private static void DrawMiniConnections(DrawingContext context, FlowCanvasState state, MinimapTransform transform)
    {
        var pen = new Pen(Brush.Parse("#3a7ab8"), 1);
        foreach (var connection in state.Graph.Connections)
        {
            var from = state.FindNode(connection.From);
            var to = state.FindNode(connection.To);
            if (from == null || to == null)
                continue;

            var start = transform.SceneToMinimap(OutputPort(from));
            var end = transform.SceneToMinimap(InputPort(to));
            context.DrawLine(pen, start, end);
        }
    }

    private static void DrawMiniNodes(DrawingContext context, FlowCanvasState state, MinimapTransform transform)
    {
        foreach (var node in state.Graph.Nodes)
        {
            var topLeft = transform.SceneToMinimap(new Point(node.X, node.Y));
            var size = new Size(
                Math.Max(4, FlowNodeMetadata.NodeWidth * transform.Scale),
                Math.Max(3, FlowNodeMetadata.NodeHeight * transform.Scale));
            var rect = new Rect(topLeft, size);
            var accent = Color.Parse(FlowNodeMetadata.GetAccentColor(FlowNodeMetadata.GetCategory(node.NodeType)));
            state.RunStateByNodeId.TryGetValue(node.Id, out var runState);
            var selected = state.SelectedNodeIds.Contains(node.Id);

            IBrush fill = runState switch
            {
                FlowNodeRunState.Success => new SolidColorBrush(Color.FromArgb(230, 46, 204, 113)),
                FlowNodeRunState.Error => new SolidColorBrush(Color.FromArgb(230, 255, 82, 82)),
                FlowNodeRunState.Running => new SolidColorBrush(Color.FromArgb(230, 255, 176, 32)),
                _ => new SolidColorBrush(Color.FromArgb(220, accent.R, accent.G, accent.B)),
            };
            context.DrawRectangle(fill, null, rect, 2, 2);

            var borderColor = runState switch
            {
                FlowNodeRunState.Success => "#2ecc71",
                FlowNodeRunState.Error => "#ff5252",
                FlowNodeRunState.Running => "#ffb020",
                _ when selected => "#6bb8ff",
                _ => "#2a3848",
            };
            var borderWidth = runState != FlowNodeRunState.Idle || selected ? 1.4 : 0.8;
            context.DrawRectangle(null, new Pen(Brush.Parse(borderColor), borderWidth), rect, 2, 2);
        }
    }

    private void DrawViewportRect(
        DrawingContext context,
        FlowCanvasState state,
        Rect mapRect,
        MinimapTransform transform,
        double scale)
    {
        var canvas = CanvasTarget;
        if (canvas == null || canvas.Bounds.Width <= 0 || canvas.Bounds.Height <= 0)
            return;

        var viewportScene = GetViewportSceneRect(state, canvas.Bounds.Width, canvas.Bounds.Height);
        var topLeft = transform.SceneToMinimap(viewportScene.TopLeft);
        var bottomRight = transform.SceneToMinimap(viewportScene.BottomRight);
        var viewportMini = new Rect(topLeft, bottomRight);

        var fill = new SolidColorBrush(Color.Parse("#4da3ff"), 0.12);
        var pen = new Pen(Brush.Parse("#7ec8ff"), 1.2);
        context.DrawRectangle(fill, pen, viewportMini.Intersect(mapRect), 1, 1);
    }

    private static Rect GetViewportSceneRect(FlowCanvasState state, double viewportWidth, double viewportHeight)
    {
        var x0 = (0 - state.PanX) / state.Zoom;
        var y0 = (0 - state.PanY) / state.Zoom;
        var x1 = (viewportWidth - state.PanX) / state.Zoom;
        var y1 = (viewportHeight - state.PanY) / state.Zoom;
        return new Rect(
            Math.Min(x0, x1),
            Math.Min(y0, y1),
            Math.Abs(x1 - x0),
            Math.Abs(y1 - y0));
    }

    private static Point OutputPort(FlowGraphNode node) =>
        new(node.X + FlowNodeMetadata.NodeWidth / 2, node.Y);

    private static Point InputPort(FlowGraphNode node) =>
        new(node.X + FlowNodeMetadata.NodeWidth / 2, node.Y + FlowNodeMetadata.NodeHeight);

    private static Point MinimapToScene(Point minimapPoint, MinimapTransform transform) =>
        new(
            (minimapPoint.X - transform.OffsetX) / transform.Scale,
            (minimapPoint.Y - transform.OffsetY) / transform.Scale);

    private static void DrawCenteredHint(DrawingContext context, Rect bounds, string text)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default),
            11,
            Brush.Parse("#6a7a88"));
        context.DrawText(
            formatted,
            new Point(
                (bounds.Width - formatted.Width) / 2,
                (bounds.Height - formatted.Height) / 2));
    }

    private readonly record struct MinimapTransform(double Scale, double OffsetX, double OffsetY)
    {
        public Point SceneToMinimap(Point scene) =>
            new(scene.X * Scale + OffsetX, scene.Y * Scale + OffsetY);
    }
}
