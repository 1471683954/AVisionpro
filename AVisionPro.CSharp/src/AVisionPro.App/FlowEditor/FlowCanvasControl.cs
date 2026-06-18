using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AVisionPro.Core.Flow;

namespace AVisionPro.App.FlowEditor;

public sealed class FlowCanvasControl : Control
{
  public static readonly StyledProperty<FlowCanvasState?> CanvasStateProperty =
      AvaloniaProperty.Register<FlowCanvasControl, FlowCanvasState?>(nameof(CanvasState));

  private Point? _dragStartScreen;
  private Point? _dragStartNodePos;
  private Dictionary<string, Point>? _dragNodeStartPositions;
  private string? _dragNodeId;
  private string? _clickTrackNodeId;
  private Point? _clickTrackStartScreen;
  private bool _panning;
  private Point _panStart;
  private double _panStartX;
  private double _panStartY;
  private bool _spacePressed;
  private Rect? _rubberBandScreen;
  private Point? _rubberStartScreen;
  private bool _rubberAppend;
  private string? _connectingFromId;
  private Point? _connectionPressScreen;
  private Point? _connectionPreviewScreen;
  private bool _connectionDragging;
  private DateTime _lastNodeClickUtc;
  private string? _lastNodeClickId;
  private Point? _lastNodeClickScreen;
  private string? _lastNodePressId;
  private Point? _lastNodePressScreen;
  private DateTime _lastNodePressUtc;
  private bool _nodeDragActive;
  private bool _multiDragActive;
  private static readonly int DoubleClickMs = GetDoubleClickTimeoutMs();
  private static readonly double DoubleClickDistance = GetDoubleClickDistance();
  private const double DragStartThreshold = 5;
  private DispatcherTimer? _runPulseTimer;
  private bool _runPulsePhase;

  static FlowCanvasControl()
  {
    FocusableProperty.OverrideDefaultValue<FlowCanvasControl>(true);
    ClipToBoundsProperty.OverrideDefaultValue<FlowCanvasControl>(true);
  }

  public FlowCanvasControl()
  {
    CanvasStateProperty.Changed.AddClassHandler<FlowCanvasControl>((control, _) => control.InvalidateVisual());
    DragDrop.SetAllowDrop(this, true);
    AddHandler(DragDrop.DragOverEvent, OnDragOver);
    AddHandler(DragDrop.DropEvent, OnDrop);
  }

  public FlowCanvasState? CanvasState
  {
    get => GetValue(CanvasStateProperty);
    set => SetValue(CanvasStateProperty, value);
  }

  public event EventHandler? ZoomChanged;
  public event EventHandler<FlowNodeDropEventArgs>? NodeDropped;
  public event EventHandler<FlowCanvasContextRequestEventArgs>? ContextMenuRequested;
  public event EventHandler<FlowNodeDoubleClickEventArgs>? NodeDoubleClicked;

  protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
  {
    base.OnAttachedToVisualTree(e);
    if (CanvasState != null)
      CanvasState.Changed += OnCanvasChanged;
  }

  protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
  {
    if (CanvasState != null)
      CanvasState.Changed -= OnCanvasChanged;
    StopRunPulseTimer();
    base.OnDetachedFromVisualTree(e);
  }

  private void OnCanvasChanged()
  {
    InvalidateVisual();
    UpdateRunPulseTimer();
  }

  private void UpdateRunPulseTimer()
  {
    var hasRunning = CanvasState?.RunStateByNodeId.Values
        .Any(state => state == FlowNodeRunState.Running) == true;
    if (!hasRunning)
    {
      StopRunPulseTimer();
      return;
    }

    _runPulseTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
    _runPulseTimer.Tick -= OnRunPulseTick;
    _runPulseTimer.Tick += OnRunPulseTick;
    if (!_runPulseTimer.IsEnabled)
      _runPulseTimer.Start();
  }

  private void StopRunPulseTimer()
  {
    if (_runPulseTimer == null)
      return;
    _runPulseTimer.Stop();
    _runPulseTimer.Tick -= OnRunPulseTick;
    _runPulsePhase = false;
  }

  private void OnRunPulseTick(object? sender, EventArgs e)
  {
    _runPulsePhase = !_runPulsePhase;
    InvalidateVisual();
  }

  public void FitContent()
  {
    var state = CanvasState;
    if (state == null || state.Graph.Nodes.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
      return;

    var minX = state.Graph.Nodes.Min(node => node.X);
    var minY = state.Graph.Nodes.Min(node => node.Y);
    var maxX = state.Graph.Nodes.Max(node => node.X + FlowNodeMetadata.NodeWidth);
    var maxY = state.Graph.Nodes.Max(node => node.Y + FlowNodeMetadata.NodeHeight);
    var contentWidth = Math.Max(1, maxX - minX);
    var contentHeight = Math.Max(1, maxY - minY);
    var padding = 60.0;
    var scaleX = (Bounds.Width - padding * 2) / contentWidth;
    var scaleY = (Bounds.Height - padding * 2) / contentHeight;
    state.Zoom = Math.Clamp(Math.Min(scaleX, scaleY), 0.25, 3.0);
    state.PanX = (Bounds.Width - (minX + maxX) * state.Zoom) / 2;
    state.PanY = (Bounds.Height - (minY + maxY) * state.Zoom) / 2;
    state.NotifyChanged();
    ZoomChanged?.Invoke(this, EventArgs.Empty);
  }

  public void ZoomBy(double factor)
  {
    var state = CanvasState;
    if (state == null)
      return;
    state.Zoom = Math.Clamp(state.Zoom * factor, 0.25, 3.0);
    state.NotifyChanged();
    ZoomChanged?.Invoke(this, EventArgs.Empty);
  }

  public void ResetZoom()
  {
    var state = CanvasState;
    if (state == null)
      return;
    state.Zoom = 1.0;
    state.NotifyChanged();
    ZoomChanged?.Invoke(this, EventArgs.Empty);
  }

  public Point ViewportCenterScene()
  {
    var state = CanvasState;
    if (state == null)
      return new Point(0, 0);
    return ScreenToScene(new Point(Bounds.Width / 2, Bounds.Height / 2), state);
  }

  public override void Render(DrawingContext context)
  {
    var state = CanvasState;
    if (state == null)
      return;

    context.FillRectangle(Brush.Parse("#141c26"), new Rect(Bounds.Size));
    DrawGrid(context, state);

    foreach (var connection in state.Graph.Connections)
      DrawConnection(context, state, connection);

    if (!string.IsNullOrEmpty(state.PendingConnectionFromId))
    {
      var from = state.FindNode(state.PendingConnectionFromId);
      var previewScreen = _connectionPreviewScreen ?? _connectionPressScreen;
      if (from != null && previewScreen is Point cursor)
        DrawPreviewConnection(context, state, OutputPort(from), ScreenToScene(cursor, state));
    }

    foreach (var node in state.Graph.Nodes)
      DrawNode(context, state, node, _runPulsePhase);

    if (_rubberBandScreen is Rect band)
    {
      var brush = new SolidColorBrush(Color.Parse("#4da3ff"), 0.15);
      var pen = new Pen(Brush.Parse("#4da3ff"), 1, dashStyle: DashStyle.Dash);
      context.DrawRectangle(brush, pen, band);
    }
  }

  protected override void OnPointerPressed(PointerPressedEventArgs e)
  {
    base.OnPointerPressed(e);
    Focus();
    var state = CanvasState;
    if (state == null)
      return;

    var point = e.GetPosition(this);
    var scene = ScreenToScene(point, state);
    var props = e.GetCurrentPoint(this).Properties;

    if (props.IsMiddleButtonPressed || (props.IsLeftButtonPressed && _spacePressed))
    {
      _panning = true;
      _panStart = point;
      _panStartX = state.PanX;
      _panStartY = state.PanY;
      e.Handled = true;
      return;
    }

    if (props.IsRightButtonPressed)
    {
      var connection = HitConnection(point, state);
      if (connection != null)
      {
        state.SelectConnection(connection.From, connection.To);
        ContextMenuRequested?.Invoke(this, new FlowCanvasContextRequestEventArgs
        {
          Kind = FlowCanvasContextKind.Connection,
          Connection = connection,
          ScreenPosition = point,
        });
        e.Handled = true;
        return;
      }

      var node = HitNode(scene, state);
      if (node != null)
      {
        if (!state.SelectedNodeIds.Contains(node.Id))
          state.SelectNode(node.Id);

        ContextMenuRequested?.Invoke(this, new FlowCanvasContextRequestEventArgs
        {
          Kind = FlowCanvasContextKind.Node,
          Node = node,
          ScreenPosition = point,
        });
        e.Handled = true;
        return;
      }

      ContextMenuRequested?.Invoke(this, new FlowCanvasContextRequestEventArgs
      {
        Kind = FlowCanvasContextKind.Canvas,
        ScreenPosition = point,
      });
      e.Handled = true;
      return;
    }

    if (!props.IsLeftButtonPressed)
      return;

    if (!state.ReadOnly)
    {
      var outputNode = FindNodeAtOutputPort(point, state);
      if (outputNode != null)
      {
        if (state.PendingConnectionFromId == outputNode.Id)
        {
          CancelConnectionInteraction(state);
          e.Pointer.Capture(null);
        }
        else
        {
          state.StartConnection(outputNode.Id);
          _connectingFromId = outputNode.Id;
          _connectionPressScreen = point;
          _connectionPreviewScreen = point;
          _connectionDragging = false;
          e.Pointer.Capture(this);
        }

        e.Handled = true;
        return;
      }

      if (!string.IsNullOrEmpty(state.PendingConnectionFromId))
      {
        var target = FindConnectionTarget(point, state);
        if (target != null && target.Id != state.PendingConnectionFromId)
        {
          state.TryCreateConnection(state.PendingConnectionFromId, target.Id);
          CancelConnectionInteraction(state);
          e.Handled = true;
          return;
        }
      }
    }

    var hitNode = HitNode(scene, state);
    if (hitNode != null)
    {
      if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        state.ToggleSelection(hitNode.Id);
      else if (!state.SelectedNodeIds.Contains(hitNode.Id))
        state.SelectNode(hitNode.Id);

      if (IsNodeDoublePress(hitNode.Id, point)
          || e.ClickCount >= 2)
      {
        if (TryOpenNodeSettingsOnDoubleClick(scene, state))
        {
          e.Pointer.Capture(null);
          e.Handled = true;
          return;
        }
      }

      RecordNodePress(hitNode.Id, point);
      _nodeDragActive = false;
      _multiDragActive = false;

      if (string.IsNullOrEmpty(state.PendingConnectionFromId))
      {
        _clickTrackNodeId = hitNode.Id;
        _clickTrackStartScreen = point;
      }

      if (!state.ReadOnly && string.IsNullOrEmpty(state.PendingConnectionFromId))
      {
        _dragNodeId = hitNode.Id;
        _dragStartScreen = point;
        _dragStartNodePos = new Point(hitNode.X, hitNode.Y);
        if (state.SelectedNodeIds.Count > 1 && state.SelectedNodeIds.Contains(hitNode.Id))
        {
          _dragNodeStartPositions = new Dictionary<string, Point>();
          foreach (var id in state.SelectedNodeIds)
          {
            var n = state.FindNode(id);
            if (n != null)
              _dragNodeStartPositions[id] = new Point(n.X, n.Y);
          }
        }
      }

      e.Pointer.Capture(this);
      e.Handled = true;
      return;
    }

    if (state.PendingConnectionFromId != null && _connectionDragging)
      CancelConnectionInteraction(state);
    else if (state.PendingConnectionFromId != null)
    {
      // 保留待连线状态，等待下一次点击目标
    }
    else
      state.CancelPendingConnection();

    var hitConnection = HitConnection(point, state);
    if (hitConnection != null)
    {
      state.SelectConnection(hitConnection.From, hitConnection.To);
      e.Handled = true;
      return;
    }

    _rubberStartScreen = point;
    _rubberBandScreen = new Rect(point, point);
    _rubberAppend = e.KeyModifiers.HasFlag(KeyModifiers.Control);
    ClearNodePressTracking();
    e.Pointer.Capture(this);
    e.Handled = true;
  }

  protected override void OnPointerMoved(PointerEventArgs e)
  {
    base.OnPointerMoved(e);
    var state = CanvasState;
    if (state == null)
      return;

    var point = e.GetPosition(this);

    if (_panning)
    {
      state.PanX = _panStartX + (point.X - _panStart.X);
      state.PanY = _panStartY + (point.Y - _panStart.Y);
      state.NotifyChanged();
      e.Handled = true;
      return;
    }

    if (_rubberStartScreen is Point start)
    {
      _rubberBandScreen = new Rect(
          Math.Min(start.X, point.X),
          Math.Min(start.Y, point.Y),
          Math.Abs(point.X - start.X),
          Math.Abs(point.Y - start.Y));
      InvalidateVisual();
      e.Handled = true;
      return;
    }

    if (_dragNodeStartPositions != null && _dragStartScreen is Point multiDragStart && !state.ReadOnly)
    {
      if (!ExceededDragThreshold(multiDragStart, point, ref _multiDragActive))
        return;

      var delta = (point - multiDragStart) / state.Zoom;
      state.MoveNodes(_dragNodeStartPositions, delta.X, delta.Y);
      e.Handled = true;
      return;
    }

    if (_dragNodeId != null && _dragStartScreen is Point dragStart && _dragStartNodePos is Point nodeStart && !state.ReadOnly)
    {
      if (!ExceededDragThreshold(dragStart, point, ref _nodeDragActive))
        return;

      var delta = (point - dragStart) / state.Zoom;
      state.MoveNode(_dragNodeId, nodeStart.X + delta.X, nodeStart.Y + delta.Y);
      e.Handled = true;
      return;
    }

    if (!string.IsNullOrEmpty(_connectingFromId) && _connectionPressScreen is Point press)
    {
      if (!_connectionDragging && DistanceScreen(press, point) > 4)
        _connectionDragging = true;
      _connectionPreviewScreen = point;
      InvalidateVisual();
      e.Handled = true;
      return;
    }

    if (!string.IsNullOrEmpty(state.PendingConnectionFromId))
    {
      _connectionPreviewScreen = point;
      InvalidateVisual();
    }
  }

  protected override void OnPointerReleased(PointerReleasedEventArgs e)
  {
    base.OnPointerReleased(e);
    var state = CanvasState;
    if (state == null)
      return;

    var point = e.GetPosition(this);

    if (_connectingFromId != null)
    {
      if (_connectionDragging && !state.ReadOnly)
      {
        var target = FindConnectionTarget(point, state);
        if (target != null && target.Id != _connectingFromId)
          state.TryCreateConnection(_connectingFromId, target.Id);
        else
          state.CancelPendingConnection();

        CancelConnectionInteraction(state);
      }

      e.Pointer.Capture(null);
      InvalidateVisual();
    }

    if (_rubberBandScreen is Rect band && _rubberStartScreen is Point rubberStart)
    {
      if (band.Width > 3 || band.Height > 3)
      {
        var topLeft = ScreenToScene(band.TopLeft, state);
        var bottomRight = ScreenToScene(band.BottomRight, state);
        var sceneRect = new Rect(topLeft, bottomRight);
        state.SelectNodesInSceneRect(sceneRect, _rubberAppend);
      }
      else if (!_rubberAppend)
      {
        state.ClearSelection();
      }
    }

    if (_clickTrackNodeId != null && _clickTrackStartScreen is Point clickStart && !_nodeDragActive && !_multiDragActive)
    {
      if (DistanceScreen(clickStart, point) <= DoubleClickDistance)
      {
        var now = DateTime.UtcNow;
        if (_lastNodeClickId == _clickTrackNodeId
            && _lastNodeClickScreen is Point lastClick
            && DistanceScreen(lastClick, point) <= DoubleClickDistance
            && (now - _lastNodeClickUtc).TotalMilliseconds <= DoubleClickMs)
        {
          var clickedNode = state.FindNode(_clickTrackNodeId);
          if (clickedNode != null)
            NodeDoubleClicked?.Invoke(this, new FlowNodeDoubleClickEventArgs(clickedNode));
          _lastNodeClickId = null;
        }
        else
        {
          _lastNodeClickId = _clickTrackNodeId;
          _lastNodeClickUtc = now;
          _lastNodeClickScreen = point;
        }
      }
      else
      {
        _lastNodeClickId = null;
      }
    }

    e.Pointer.Capture(null);
    _panning = false;
    _dragNodeId = null;
    _clickTrackNodeId = null;
    _clickTrackStartScreen = null;
    _dragStartScreen = null;
    _dragStartNodePos = null;
    _dragNodeStartPositions = null;
    _nodeDragActive = false;
    _multiDragActive = false;
    _rubberBandScreen = null;
    _rubberStartScreen = null;
    _rubberAppend = false;
    InvalidateVisual();
  }

  protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
  {
    base.OnPointerWheelChanged(e);
    var state = CanvasState;
    if (state == null)
      return;

    var factor = e.Delta.Y > 0 ? 1.1 : 1 / 1.1;
    var before = ScreenToScene(e.GetPosition(this), state);
    state.Zoom = Math.Clamp(state.Zoom * factor, 0.25, 3.0);
    var after = ScreenToScene(e.GetPosition(this), state);
    state.PanX += (after.X - before.X) * state.Zoom;
    state.PanY += (after.Y - before.Y) * state.Zoom;
    state.NotifyChanged();
    ZoomChanged?.Invoke(this, EventArgs.Empty);
    e.Handled = true;
  }

  protected override void OnKeyDown(KeyEventArgs e)
  {
    base.OnKeyDown(e);
    var state = CanvasState;
    if (state == null)
      return;

    if (e.Key is Key.Delete or Key.Back && !state.ReadOnly)
    {
      state.DeleteSelected();
      e.Handled = true;
    }
    else if (e.Key == Key.Space)
    {
      _spacePressed = true;
    }
  }

  protected override void OnKeyUp(KeyEventArgs e)
  {
    base.OnKeyUp(e);
    if (e.Key == Key.Space)
      _spacePressed = false;
  }

  private void DrawGrid(DrawingContext context, FlowCanvasState state)
  {
    var fine = Color.Parse("#1e2a36");
    var coarse = Color.Parse("#283848");
    var step = FlowNodeMetadata.GridSize * state.Zoom;
    if (step < 4)
      return;

    var width = Bounds.Width;
    var height = Bounds.Height;
    var startX = state.PanX % step;
    var startY = state.PanY % step;
    var finePen = new Pen(new SolidColorBrush(fine), 1);

    for (var x = startX; x < width; x += step)
      context.DrawLine(finePen, new Point(x, 0), new Point(x, height));
    for (var y = startY; y < height; y += step)
      context.DrawLine(finePen, new Point(0, y), new Point(width, y));

    var coarseStep = step * 5;
  }

  private static void DrawConnection(DrawingContext context, FlowCanvasState state, FlowGraphConnection connection)
  {
    var from = state.FindNode(connection.From);
    var to = state.FindNode(connection.To);
    if (from == null || to == null)
      return;

    var start = SceneToScreen(OutputPort(from), state);
    var end = SceneToScreen(InputPort(to), state);
    var path = BuildConnectionPath(start, end);
    var pen = new Pen(Brush.Parse("#52b8ff"), 2.5);
    context.DrawGeometry(null, pen, path);

    if (connection.BranchIndex >= 0)
    {
      var mid = new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2);
      DrawBranchBadge(
          context,
          mid,
          (connection.BranchIndex + 1).ToString(CultureInfo.InvariantCulture),
          state.Zoom);
    }
  }

  private static void DrawPreviewConnection(DrawingContext context, FlowCanvasState state, Point startScene, Point endScene)
  {
    var start = SceneToScreen(startScene, state);
    var end = SceneToScreen(endScene, state);
    var path = BuildConnectionPath(start, end);
    var pen = new Pen(Brush.Parse("#3ddc84"), 2, dashStyle: DashStyle.Dash);
    context.DrawGeometry(null, pen, path);
  }

  private static void DrawNode(DrawingContext context, FlowCanvasState state, FlowGraphNode node, bool runPulsePhase)
  {
    var z = state.Zoom;
    var topLeft = SceneToScreen(new Point(node.X, node.Y), state);

    using (context.PushTransform(Matrix.CreateTranslation(topLeft.X, topLeft.Y)))
    using (context.PushTransform(Matrix.CreateScale(z, z)))
    {
      DrawNodeContent(context, state, node, runPulsePhase);
    }
  }

  private static void DrawNodeContent(DrawingContext context, FlowCanvasState state, FlowGraphNode node, bool runPulsePhase)
  {
    const double width = FlowNodeMetadata.NodeWidth;
    const double height = FlowNodeMetadata.NodeHeight;
    const double corner = 8;
    const double accentWidth = 5;
    const double headerHeight = 24;

    var rect = new Rect(0, 0, width, height);
    var type = node.NodeType;
    var accent = Color.Parse(FlowNodeMetadata.GetAccentColor(FlowNodeMetadata.GetCategory(type)));
    var baseColor = Color.Parse(FlowNodeMetadata.GetTypeColor(type));
    var enabled = FlowNodeConfigDefaults.IsModuleEnabled(node.Config);
    state.RunStateByNodeId.TryGetValue(node.Id, out var runState);
    var selected = state.SelectedNodeIds.Contains(node.Id);
    var pending = state.PendingConnectionFromId == node.Id;

    using (context.PushOpacity(enabled ? 1.0 : 0.52))
    {
      var shadow = new Rect(rect.X + 2, rect.Y + 2, rect.Width, rect.Height);
      context.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), null, shadow, corner, corner);

      var bodyRect = new Rect(rect.X + 1, rect.Y + 1, rect.Width - 2, rect.Height - 2);
      if (runState != FlowNodeRunState.Idle)
        DrawRunStateFill(context, bodyRect, corner, runState);

      var bodyBorderColor = runState switch
      {
        FlowNodeRunState.Success => Color.Parse(FlowNodeRunStateNames.GetColor(runState)),
        FlowNodeRunState.Error => Color.Parse(FlowNodeRunStateNames.GetColor(runState)),
        FlowNodeRunState.Running => Color.Parse(FlowNodeRunStateNames.GetColor(runState)),
        _ => AdjustColor(accent, 1.35),
      };
      context.DrawRectangle(
          Brush.Parse("#1a222c"),
          new Pen(new SolidColorBrush(bodyBorderColor), runState != FlowNodeRunState.Idle ? 2.0 : 1.5),
          bodyRect,
          corner,
          corner);

      var barColor = runState != FlowNodeRunState.Idle
          ? Color.Parse(FlowNodeRunStateNames.GetColor(runState))
          : accent;
      context.DrawRectangle(
          new SolidColorBrush(barColor),
          null,
          new Rect(rect.X, rect.Y, accentWidth, rect.Height),
          4,
          4);

      var headerBrush = CreateHeaderBrush(baseColor, runState);
      context.DrawRectangle(
          headerBrush,
          null,
          new Rect(rect.X + accentWidth, rect.Y, rect.Width - accentWidth, headerHeight));

      var iconBox = new Rect(rect.X + accentWidth + 6, rect.Y + 4, 20, 18);
      context.DrawRectangle(
          new SolidColorBrush(AdjustColor(baseColor, 0.75)),
          new Pen(new SolidColorBrush(AdjustColor(baseColor, 1.15)), 1),
          iconBox,
          4,
          4);
      DrawCenteredText(
          context,
          FlowNodeMetadata.GetIcon(type),
          iconBox,
          11,
          Brushes.White,
          FontWeight.Bold);

      DrawTextInRect(
          context,
          node.Title,
          new Rect(rect.X + accentWidth + 30, rect.Y + 4, rect.Width - accentWidth - 36, 18),
          12,
          Brush.Parse("#f0f4f8"),
          FontWeight.Bold,
          TextAlignment.Left);

      var hint = enabled ? GetNodeHint(node, state) : "已禁用 · 流程运行时将跳过";
      DrawTextInRect(
          context,
          hint,
          new Rect(rect.X + accentWidth + 10, rect.Y + headerHeight + 5, rect.Width - accentWidth - 16, 18),
          10,
          Brush.Parse("#8a9aaa"),
          FontWeight.Normal,
          TextAlignment.Left);

      if (runState != FlowNodeRunState.Idle)
        DrawRunStateBadge(context, rect, runState);

      if (state.DurationMsByNodeId.TryGetValue(node.Id, out var duration) && duration >= 0)
        DrawDurationLabel(context, rect, duration, runState);

      DrawNodeStateOverlay(context, rect, corner, selected, pending, runState, runPulsePhase);

      DrawPort(
          context,
          new Point(width / 2, 0),
          isInput: true,
          active: state.PendingConnectionFromId != null,
          zoom: 1.0);
      DrawPort(
          context,
          new Point(width / 2, height),
          isInput: false,
          active: pending,
          zoom: 1.0);
    }
  }

  private static string GetNodeHint(FlowGraphNode node, FlowCanvasState state)
  {
    if (node.NodeType != FlowNodeType.Branch)
      return FlowNodeMetadata.GetHint(node.NodeType);

    var config = node.Config;
    if (config.ValueKind != JsonValueKind.Object
        || !config.TryGetProperty("branches", out var branches)
        || branches.ValueKind != JsonValueKind.Array)
    {
      return FlowNodeMetadata.GetHint(FlowNodeType.Branch);
    }

    var total = branches.GetArrayLength();
    var configured = 0;
    foreach (var value in branches.EnumerateArray())
    {
      if (value.ValueKind == JsonValueKind.Object
          && value.TryGetProperty("sourceNodeId", out var source)
          && !string.IsNullOrWhiteSpace(source.GetString()))
      {
        configured++;
      }
    }

    var wired = state.Graph.Connections.Count(conn => conn.From == node.Id && conn.BranchIndex >= 0);
    return $"{total}条分支（{configured}已配输入，{wired}已连线）";
  }

  private static void DrawRunStateFill(
      DrawingContext context,
      Rect bodyRect,
      double corner,
      FlowNodeRunState runState)
  {
    var stateColor = Color.Parse(FlowNodeRunStateNames.GetColor(runState));
    var alpha = runState switch
    {
      FlowNodeRunState.Running => (byte)34,
      FlowNodeRunState.Success => (byte)42,
      FlowNodeRunState.Error => (byte)46,
      _ => (byte)0,
    };
    context.DrawRectangle(
        new SolidColorBrush(Color.FromArgb(alpha, stateColor.R, stateColor.G, stateColor.B)),
        null,
        bodyRect,
        corner,
        corner);
  }

  private static IBrush CreateHeaderBrush(Color baseColor, FlowNodeRunState runState)
  {
    if (runState == FlowNodeRunState.Idle)
    {
      return new LinearGradientBrush
      {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
          new GradientStop(AdjustColor(baseColor, 1.08), 0),
          new GradientStop(AdjustColor(baseColor, 0.85), 1),
        },
      };
    }

    var stateColor = Color.Parse(FlowNodeRunStateNames.GetColor(runState));
    return new LinearGradientBrush
    {
      StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
      EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
      GradientStops =
      {
        new GradientStop(BlendColor(baseColor, stateColor, 0.45), 0),
        new GradientStop(AdjustColor(baseColor, 0.82), 1),
      },
    };
  }

  private static Color BlendColor(Color a, Color b, double ratio)
  {
    ratio = Math.Clamp(ratio, 0, 1);
    return Color.FromArgb(
        a.A,
        (byte)(a.R + (b.R - a.R) * ratio),
        (byte)(a.G + (b.G - a.G) * ratio),
        (byte)(a.B + (b.B - a.B) * ratio));
  }

  private static void DrawNodeStateOverlay(
      DrawingContext context,
      Rect rect,
      double corner,
      bool selected,
      bool pending,
      FlowNodeRunState runState,
      bool runPulsePhase)
  {
    var overlay = new Rect(rect.X + 0.5, rect.Y + 0.5, rect.Width - 1, rect.Height - 1);

    if (runState != FlowNodeRunState.Idle)
    {
      var stateColor = Color.Parse(FlowNodeRunStateNames.GetColor(runState));
      var glowAlpha = runState == FlowNodeRunState.Running && runPulsePhase ? (byte)70 : (byte)42;
      var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(glowAlpha, stateColor.R, stateColor.G, stateColor.B)), 7);
      context.DrawRectangle(null, glowPen, overlay, corner, corner);

      var borderPen = new Pen(new SolidColorBrush(stateColor), 3);
      if (runState == FlowNodeRunState.Running)
        borderPen.DashStyle = runPulsePhase ? DashStyle.Dash : null;
      context.DrawRectangle(null, borderPen, overlay, corner, corner);
    }
    else if (pending)
    {
      var pen = new Pen(Brush.Parse("#2ecc71"), 3) { DashStyle = DashStyle.Dash };
      context.DrawRectangle(null, pen, overlay, corner, corner);
    }

    if (selected)
    {
      var fill = new SolidColorBrush(Color.Parse("#4da3ff"), 0.12);
      var pen = new Pen(Brush.Parse("#4da3ff"), 1.5, dashStyle: DashStyle.Dash);
      context.DrawRectangle(fill, pen, overlay, corner, corner);
    }
  }

  private static void DrawRunStateBadge(DrawingContext context, Rect nodeRect, FlowNodeRunState runState)
  {
    var label = runState switch
    {
      FlowNodeRunState.Success => "✓",
      FlowNodeRunState.Error => "✕",
      FlowNodeRunState.Running => "●",
      _ => FlowNodeRunStateNames.GetBadgeLabel(runState),
    };
    var caption = FlowNodeRunStateNames.GetBadgeLabel(runState);
    var display = string.IsNullOrEmpty(caption) ? label : $"{label} {caption}";
    var stateColor = Color.Parse(FlowNodeRunStateNames.GetColor(runState));
    const double fontSize = 9;
    var text = new FormattedText(
        display,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, runState == FlowNodeRunState.Running ? FontWeight.Bold : FontWeight.SemiBold),
        fontSize,
        new SolidColorBrush(AdjustColor(stateColor, 1.15)));
    var badgeWidth = text.Width + 12;
    var badgeHeight = 16;
    var badgeRect = new Rect(nodeRect.Right - badgeWidth - 6, nodeRect.Y + 4, badgeWidth, badgeHeight);
    var bgAlpha = runState switch
    {
      FlowNodeRunState.Success => (byte)72,
      FlowNodeRunState.Error => (byte)78,
      FlowNodeRunState.Running => (byte)64,
      _ => (byte)40,
    };
    context.DrawRectangle(
        new SolidColorBrush(Color.FromArgb(bgAlpha, stateColor.R, stateColor.G, stateColor.B)),
        new Pen(new SolidColorBrush(stateColor), 1.2),
        badgeRect,
        3,
        3);
    context.DrawText(text, new Point(badgeRect.X + (badgeRect.Width - text.Width) / 2, badgeRect.Y + (badgeRect.Height - text.Height) / 2));
  }

  private static void DrawDurationLabel(DrawingContext context, Rect nodeRect, long durationMs, FlowNodeRunState runState)
  {
    var color = runState switch
    {
      FlowNodeRunState.Success => "#2ecc71",
      FlowNodeRunState.Error => "#ff5252",
      FlowNodeRunState.Running => "#ffb020",
      _ => "#8a9aaa",
    };
    var text = new FormattedText(
        $"耗时 {FormatDuration(durationMs)}",
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default),
        9,
        Brush.Parse(color));
    context.DrawText(text, new Point(nodeRect.X + 8, nodeRect.Bottom - 20));
  }

  private static void DrawCenteredText(
      DrawingContext context,
      string text,
      Rect bounds,
      double fontSize,
      IBrush brush,
      FontWeight weight)
  {
    var formatted = new FormattedText(
        text,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, weight),
        fontSize,
        brush);
    context.DrawText(
        formatted,
        new Point(
            Math.Round(bounds.X + (bounds.Width - formatted.Width) / 2),
            Math.Round(bounds.Y + (bounds.Height - formatted.Height) / 2)));
  }

  private static void DrawTextInRect(
      DrawingContext context,
      string text,
      Rect bounds,
      double fontSize,
      IBrush brush,
      FontWeight weight,
      TextAlignment alignment)
  {
    var formatted = new FormattedText(
        text,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, weight),
        fontSize,
        brush)
    {
      MaxTextWidth = bounds.Width,
      Trimming = TextTrimming.CharacterEllipsis,
    };

    var x = alignment == TextAlignment.Center
        ? bounds.X + (bounds.Width - formatted.Width) / 2
        : bounds.X;
    var y = bounds.Y + (bounds.Height - formatted.Height) / 2;
    context.DrawText(formatted, new Point(Math.Round(x), Math.Round(y)));
  }

  private static Color AdjustColor(Color color, double factor)
  {
    byte Adjust(byte channel) => (byte)Math.Clamp(channel * factor, 0, 255);
    return Color.FromArgb(color.A, Adjust(color.R), Adjust(color.G), Adjust(color.B));
  }

  private static Color AdjustColor(string hex, double factor) => AdjustColor(Color.Parse(hex), factor);

  private static void DrawPort(DrawingContext context, Point center, bool isInput, bool active, double zoom)
  {
    var radius = FlowNodeMetadata.PortRadius * Math.Max(0.85, zoom * 0.85);
    var strokeColor = isInput ? "#4da3ff" : "#3ddc84";
    var strokeWidth = active ? 3.0 : 2.0;
    var fillColor = isInput || !active ? "#141c26" : "#3ddc84";

    if (active)
    {
      context.DrawEllipse(
          new SolidColorBrush(Color.Parse(strokeColor), 0.22),
          null,
          center,
          radius + 5,
          radius + 5);
    }

    context.DrawEllipse(
        Brush.Parse(fillColor),
        new Pen(Brush.Parse(strokeColor), strokeWidth),
        center,
        radius,
        radius);
  }

  private static void DrawBranchBadge(DrawingContext context, Point center, string text, double zoom)
  {
    var radius = 10 * zoom;
    var fontSize = 10 * zoom;
    context.DrawEllipse(Brush.Parse("#c9922a"), null, center, radius, radius);
    var formatted = new FormattedText(
        text,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold),
        fontSize,
        Brushes.White);
    context.DrawText(formatted, new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
  }

  private static Geometry BuildConnectionPath(Point start, Point end)
  {
    var path = new StreamGeometry();
    using (var ctx = path.Open())
    {
      var dy = Math.Max(40, Math.Abs(end.Y - start.Y) * 0.5);
      var c1 = new Point(start.X, start.Y + dy);
      var c2 = new Point(end.X, end.Y - dy);
      ctx.BeginFigure(start, false);
      ctx.CubicBezierTo(c1, c2, end);
    }
    return path;
  }

  private static Point InputPort(FlowGraphNode node) =>
      new(node.X + FlowNodeMetadata.NodeWidth / 2, node.Y);

  private static Point OutputPort(FlowGraphNode node) =>
      new(node.X + FlowNodeMetadata.NodeWidth / 2, node.Y + FlowNodeMetadata.NodeHeight);

  private bool TryOpenNodeSettingsOnDoubleClick(Point scene, FlowCanvasState state)
  {
    var node = HitNode(scene, state);
    if (node == null)
      return false;

    if (!state.SelectedNodeIds.Contains(node.Id))
      state.SelectNode(node.Id);

    NodeDoubleClicked?.Invoke(this, new FlowNodeDoubleClickEventArgs(node));
    ClearNodePressTracking();
    _lastNodeClickId = null;
    _clickTrackNodeId = null;
    _clickTrackStartScreen = null;
    _dragNodeId = null;
    _dragStartScreen = null;
    _dragStartNodePos = null;
    _dragNodeStartPositions = null;
    _nodeDragActive = false;
    _multiDragActive = false;
    return true;
  }

  private bool IsNodeDoublePress(string nodeId, Point screen)
  {
    if (_lastNodePressId != nodeId || _lastNodePressScreen is not Point lastPress)
      return false;

    var elapsed = (DateTime.UtcNow - _lastNodePressUtc).TotalMilliseconds;
    return elapsed <= DoubleClickMs && DistanceScreen(lastPress, screen) <= DoubleClickDistance;
  }

  private void RecordNodePress(string nodeId, Point screen)
  {
    _lastNodePressId = nodeId;
    _lastNodePressScreen = screen;
    _lastNodePressUtc = DateTime.UtcNow;
  }

  private void ClearNodePressTracking()
  {
    _lastNodePressId = null;
    _lastNodePressScreen = null;
  }

  private static bool ExceededDragThreshold(Point start, Point current, ref bool active)
  {
    if (active)
      return true;

    if (Math.Abs(current.X - start.X) >= DragStartThreshold
        || Math.Abs(current.Y - start.Y) >= DragStartThreshold)
    {
      active = true;
      return true;
    }

    return false;
  }

  private static int GetDoubleClickTimeoutMs()
  {
    if (OperatingSystem.IsWindows())
    {
      try
      {
        return (int)GetDoubleClickTime();
      }
      catch
      {
        return 500;
      }
    }

    return 450;
  }

  private static double GetDoubleClickDistance()
  {
    if (OperatingSystem.IsWindows())
    {
      try
      {
        var cx = GetSystemMetrics(SystemMetricDoubleClickWidth);
        var cy = GetSystemMetrics(SystemMetricDoubleClickHeight);
        return Math.Max(4, Math.Max(cx, cy) / 2.0);
      }
      catch
      {
        return 12;
      }
    }

    return 8;
  }

  private const int SystemMetricDoubleClickWidth = 36;
  private const int SystemMetricDoubleClickHeight = 37;

  [DllImport("user32.dll")]
  private static extern uint GetDoubleClickTime();

  [DllImport("user32.dll")]
  private static extern int GetSystemMetrics(int metric);

  private static FlowGraphNode? HitNode(Point scene, FlowCanvasState state)
  {
    for (var i = state.Graph.Nodes.Count - 1; i >= 0; i--)
    {
      var node = state.Graph.Nodes[i];
      var rect = new Rect(node.X, node.Y, FlowNodeMetadata.NodeWidth, FlowNodeMetadata.NodeHeight);
      if (rect.Contains(scene))
        return node;
    }

    return null;
  }

  private static FlowGraphNode? FindNodeAtOutputPort(Point screen, FlowCanvasState state)
  {
    var scene = ScreenToSceneStatic(screen, state);
    for (var i = state.Graph.Nodes.Count - 1; i >= 0; i--)
    {
      var node = state.Graph.Nodes[i];
      if (HitOutputPortScene(scene, node))
        return node;
    }

    return null;
  }

  private static FlowGraphNode? FindConnectionTarget(Point screen, FlowCanvasState state)
  {
    var scene = ScreenToSceneStatic(screen, state);
    for (var i = state.Graph.Nodes.Count - 1; i >= 0; i--)
    {
      var node = state.Graph.Nodes[i];
      if (HitInputPortScene(scene, node))
        return node;
    }

    var directHit = HitNode(scene, state);
    if (directHit != null)
      return directHit;

    var slop = FlowNodeMetadata.ConnectionTargetSceneSlop;
    for (var i = state.Graph.Nodes.Count - 1; i >= 0; i--)
    {
      var node = state.Graph.Nodes[i];
      var rect = new Rect(
          node.X - slop,
          node.Y - slop,
          FlowNodeMetadata.NodeWidth + slop * 2,
          FlowNodeMetadata.NodeHeight + slop * 2);
      if (rect.Contains(scene))
        return node;
    }

    return null;
  }

  private void CancelConnectionInteraction(FlowCanvasState state)
  {
    state.CancelPendingConnection();
    _connectingFromId = null;
    _connectionPressScreen = null;
    _connectionPreviewScreen = null;
    _connectionDragging = false;
  }

  private static double PortHitRadiusScene() =>
      FlowNodeMetadata.PortRadius + FlowNodeMetadata.PortHitSlop;

  private static bool HitOutputPortScene(Point scene, FlowGraphNode node)
  {
    var port = OutputPort(node);
    return DistancePoint(port, scene) <= PortHitRadiusScene();
  }

  private static bool HitInputPortScene(Point scene, FlowGraphNode node)
  {
    var port = InputPort(node);
    return DistancePoint(port, scene) <= PortHitRadiusScene();
  }

  private static double DistancePoint(Point a, Point b)
  {
    var dx = a.X - b.X;
    var dy = a.Y - b.Y;
    return Math.Sqrt(dx * dx + dy * dy);
  }

  private static double DistanceScreen(Point a, Point b) => DistancePoint(a, b);

  private static FlowGraphConnection? HitConnection(Point screen, FlowCanvasState state)
  {
    var scenePoint = ScreenToSceneStatic(screen, state);
    var hitSlop = FlowNodeMetadata.ConnectionHitSceneSlop;
    for (var i = state.Graph.Connections.Count - 1; i >= 0; i--)
    {
      var connection = state.Graph.Connections[i];
      var from = state.FindNode(connection.From);
      var to = state.FindNode(connection.To);
      if (from == null || to == null)
        continue;

      var start = OutputPort(from);
      var end = InputPort(to);
      if (DistanceToConnectionPath(scenePoint, start, end) <= hitSlop)
        return connection;
    }

    return null;
  }

  private static double DistanceToConnectionPath(Point point, Point start, Point end)
  {
    var dy = Math.Max(40, Math.Abs(end.Y - start.Y) * 0.5);
    var c1 = new Point(start.X, start.Y + dy);
    var c2 = new Point(end.X, end.Y - dy);

    var minDistance = double.MaxValue;
    var previous = start;
    for (var i = 1; i <= 24; i++)
    {
      var t = i / 24.0;
      var current = CubicBezierPoint(start, c1, c2, end, t);
      minDistance = Math.Min(minDistance, DistancePointToSegment(point, previous, current));
      previous = current;
    }

    return minDistance;
  }

  private static Point CubicBezierPoint(Point p0, Point p1, Point p2, Point p3, double t)
  {
    var u = 1 - t;
    var tt = t * t;
    var uu = u * u;
    var uuu = uu * u;
    var ttt = tt * t;
    return new Point(
        uuu * p0.X + 3 * uu * t * p1.X + 3 * u * tt * p2.X + ttt * p3.X,
        uuu * p0.Y + 3 * uu * t * p1.Y + 3 * u * tt * p2.Y + ttt * p3.Y);
  }

  private static double DistancePointToSegment(Point point, Point a, Point b)
  {
    var dx = b.X - a.X;
    var dy = b.Y - a.Y;
    if (Math.Abs(dx) < 0.001 && Math.Abs(dy) < 0.001)
      return DistanceScreen(point, a);

    var t = ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / (dx * dx + dy * dy);
    t = Math.Clamp(t, 0, 1);
    var projection = new Point(a.X + t * dx, a.Y + t * dy);
    return DistanceScreen(point, projection);
  }

  private Point ScreenToScene(Point screen, FlowCanvasState state) =>
      ScreenToSceneStatic(screen, state);

  private static Point ScreenToSceneStatic(Point screen, FlowCanvasState state) =>
      new((screen.X - state.PanX) / state.Zoom, (screen.Y - state.PanY) / state.Zoom);

  private static Point SceneToScreen(Point scene, FlowCanvasState state) =>
      new(scene.X * state.Zoom + state.PanX, scene.Y * state.Zoom + state.PanY);

  private static string FormatDuration(long ms)
  {
    if (ms < 1000)
      return $"{ms}ms";
    if (ms < 10000)
      return $"{ms / 1000}.{(ms % 1000) / 100}s";
    return $"{ms / 1000}s";
  }

  private void OnDragOver(object? sender, DragEventArgs e)
  {
    var state = CanvasState;
    if (state == null || state.ReadOnly)
      return;

    if (e.Data.Contains(FlowEditorDragFormats.NodeType))
    {
      e.DragEffects = DragDropEffects.Copy;
      e.Handled = true;
    }
  }

  private void OnDrop(object? sender, DragEventArgs e)
  {
    var state = CanvasState;
    if (state == null || state.ReadOnly)
      return;

    if (!e.Data.Contains(FlowEditorDragFormats.NodeType))
      return;

    if (e.Data.Get(FlowEditorDragFormats.NodeType) is not int typeValue)
      return;

    if (!Enum.IsDefined(typeof(FlowNodeType), typeValue))
      return;

    var scene = ScreenToScene(e.GetPosition(this), state);
    NodeDropped?.Invoke(this, new FlowNodeDropEventArgs((FlowNodeType)typeValue, scene));
    e.Handled = true;
  }
}
