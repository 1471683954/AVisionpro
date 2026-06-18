using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using AVisionPro.App.FlowEditor;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;

namespace AVisionPro.App.Views;

public partial class FlowEditorWindow : Window
{
    private FlowPaletteItemViewModel? _pendingPaletteDrag;
    private Point? _pendingPaletteDragStart;

    public FlowEditorWindow(bool editable, string? schemeFilePath = null)
    {
        InitializeComponent();
        ViewModel = new FlowEditorViewModel(FlowRunnerManager.Instance, !editable);
        DataContext = ViewModel;
        ViewModel.AttachCanvas(Canvas);
        Minimap.Attach(Canvas);
        if (!string.IsNullOrEmpty(schemeFilePath))
            ViewModel.SchemeFilePath = schemeFilePath;
        ViewModel.TryLoadFromRuntimeStore();
        ViewModel.SchemeStateChanged += OnSchemeStateChanged;
        ViewModel.RequestSaveAs += OnRequestSaveAs;
        Canvas.NodeDropped += OnCanvasNodeDropped;
        Canvas.ContextMenuRequested += OnCanvasContextMenuRequested;
        Canvas.NodeDoubleClicked += OnCanvasNodeDoubleClicked;
        Loaded += OnLoaded;
        UpdateWindowTitle();
    }

    public FlowEditorViewModel ViewModel { get; }

    private void OnLoaded(object? sender, RoutedEventArgs e) =>
        ViewModel.FitCanvasCommand.Execute(null);

    private void OnSchemeStateChanged(object? sender, EventArgs e) => UpdateWindowTitle();

    private void UpdateWindowTitle() =>
        Title = $"视觉流程编辑 - {ViewModel.WindowTitleSuffix}";

    private async void OnRequestSaveAs(object? sender, EventArgs e) =>
        await SaveSchemeAsAsync();

    public async Task<bool> SaveSchemeAsAsync()
    {
        var json = ViewModel.BuildSchemeJson();
        if (string.IsNullOrEmpty(json))
        {
            ViewModel.StatusText = "保存失败：方案中没有流程，请先点击「＋」添加流程";
            return false;
        }

        var path = await FlowSchemeFileDialog.PickSaveAndWriteAsync(this, json, ViewModel.SchemeFilePath);
        if (string.IsNullOrEmpty(path))
            return false;

        ViewModel.ApplySchemeSaved(path);
        UpdateWindowTitle();
        return true;
    }

    public async Task<bool> LoadSchemeAsync()
    {
        var result = await FlowSchemeFileDialog.PickOpenAsync(this);
        if (result == null)
            return false;

        return ApplyLoadedScheme(result.Path, result.Content);
    }

    public bool ApplyLoadedScheme(string? path, string content)
    {
        if (!ViewModel.LoadSchemeFromFile(path, content))
            return false;

        UpdateWindowTitle();
        return true;
    }

    public bool SaveScheme()
    {
        if (string.IsNullOrEmpty(ViewModel.SchemeFilePath))
            return false;

        if (!ViewModel.SaveSchemeToFile(ViewModel.SchemeFilePath))
            return false;

        ViewModel.StatusText = $"方案已保存：{System.IO.Path.GetFileName(ViewModel.SchemeFilePath)}";
        UpdateWindowTitle();
        return true;
    }

    private void OnFlowListContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (ViewModel.ReadOnly || !e.TryGetPosition(FlowList, out var position))
            return;

        var flow = FindFlowAtPoint(position);
        if (flow == null)
            return;

        ViewModel.SelectedFlow = flow;
        e.Handled = true;

        var menu = new ContextMenu();
        menu.Items.Add(CreateMenuItem("重命名", async () => await RenameFlowAsync(flow)));
        menu.Items.Add(CreateMenuItem("删除流程", async () => await DeleteFlowAsync(flow)));
        menu.Open(FlowList);
    }

    private async Task DeleteFlowAsync(FlowDocumentViewModel flow)
    {
        if (ViewModel.ReadOnly)
            return;

        if (ViewModel.Flows.Count <= 1)
        {
            ViewModel.StatusText = "至少保留一个流程";
            return;
        }

        if (!await ConfirmDeleteFlowAsync(flow.Name))
            return;

        ViewModel.SelectedFlow = flow;
        ViewModel.DeleteFlowCommand.Execute(null);
    }

    private async Task<bool> ConfirmDeleteFlowAsync(string flowName)
    {
        var dialog = new Window
        {
            Title = "确认删除",
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"确定删除流程「{flowName}」吗？",
                        TextWrapping = TextWrapping.Wrap,
                    },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "确定", MinWidth = 72 },
                            new Button { Content = "取消", MinWidth = 72 },
                        },
                    },
                },
            },
        };

        if (dialog.Content is StackPanel panel
            && panel.Children[^1] is StackPanel buttons
            && buttons.Children[0] is Button ok
            && buttons.Children[1] is Button cancel)
        {
            ok.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close(false);
        }

        return await dialog.ShowDialog<bool?>(this) == true;
    }

    private FlowDocumentViewModel? FindFlowAtPoint(Point point)
    {
        foreach (var flow in ViewModel.Flows)
        {
            if (FlowList.ContainerFromItem(flow) is not Control container)
                continue;

            var topLeft = container.TranslatePoint(new Point(0, 0), FlowList);
            if (!topLeft.HasValue)
                continue;

            var rect = new Rect(topLeft.Value, container.Bounds.Size);
            if (rect.Contains(point))
                return flow;
        }

        return null;
    }

    private async Task RenameFlowAsync(FlowDocumentViewModel flow)
    {
        var dialog = new TextPromptWindow("重命名流程", "流程名称", flow.Name);
        var result = await dialog.ShowDialog<string?>(this);
        if (!string.IsNullOrWhiteSpace(result))
            ViewModel.TryRenameFlow(flow, result);
    }

    private void OnCanvasNodeDropped(object? sender, FlowNodeDropEventArgs e)
    {
        ViewModel.AddNodeAtViewportCenter(e.NodeType, e.ScenePosition);
    }

    private void OnCanvasContextMenuRequested(object? sender, FlowCanvasContextRequestEventArgs e)
    {
        var menu = new ContextMenu();

        switch (e.Kind)
        {
            case FlowCanvasContextKind.Node when e.Node != null:
                BuildNodeContextMenu(menu, e.Node);
                break;
            case FlowCanvasContextKind.Connection when e.Connection != null:
                BuildConnectionContextMenu(menu, e.Connection);
                break;
            case FlowCanvasContextKind.Canvas:
                BuildCanvasContextMenu(menu);
                break;
        }

        if (menu.Items.Count == 0)
            return;

        menu.Open(Canvas);
    }

    private void BuildNodeContextMenu(ContextMenu menu, FlowGraphNode node)
    {
        var selectedCount = ViewModel.CanvasState.SelectedNodeIds.Count;
        if (selectedCount > 1 && ViewModel.CanvasState.SelectedNodeIds.Contains(node.Id))
        {
            BuildSelectionContextMenu(menu, selectedCount);
            return;
        }

        menu.Items.Add(CreateMenuItem("设置", async () => await ViewModel.OpenNodeSettingsAsync(node, this)));
        if (!ViewModel.ReadOnly)
            menu.Items.Add(CreateMenuItem("运行", () => ViewModel.RunSingleNode(
                node.Id,
                System.Text.Json.Nodes.JsonNode.Parse(node.Config.GetRawText())?.AsObject() ?? new System.Text.Json.Nodes.JsonObject(),
                node.Title)));

        if (!ViewModel.ReadOnly)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateMenuItem("重命名", async () => await RenameNodeAsync(node)));
            menu.Items.Add(CreateMenuItem("删除节点", () => ViewModel.DeleteNode(node.Id)));
            var enabled = FlowNodeConfigDefaults.IsModuleEnabled(node.Config);
            menu.Items.Add(CreateMenuItem(enabled ? "禁用模块" : "启用模块",
                () => ViewModel.SetSelectedModulesEnabled(!enabled)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateMenuItem("从此处连线", () =>
            {
                ViewModel.CanvasState.StartConnection(node.Id);
                ViewModel.CanvasState.NotifyChanged();
            }));
        }
    }

    private void BuildSelectionContextMenu(ContextMenu menu, int count)
    {
        if (ViewModel.ReadOnly)
            return;

        menu.Items.Add(CreateMenuItem($"删除选中 ({count})", () => ViewModel.DeleteSelectedNodes()));
        menu.Items.Add(new Separator());
        menu.Items.Add(CreateMenuItem("启用模块", () => ViewModel.SetSelectedModulesEnabled(true)));
        menu.Items.Add(CreateMenuItem("禁用模块", () => ViewModel.SetSelectedModulesEnabled(false)));
    }

    private void BuildConnectionContextMenu(ContextMenu menu, FlowGraphConnection connection)
    {
        if (!ViewModel.ReadOnly)
        {
            menu.Items.Add(CreateMenuItem("删除连线", () =>
                ViewModel.DeleteConnection(connection.From, connection.To)));
        }
    }

    private void BuildCanvasContextMenu(ContextMenu menu)
    {
        menu.Items.Add(CreateMenuItem("适应窗口", () => ViewModel.FitCanvasCommand.Execute(null)));

        if (ViewModel.CanvasState.SelectedNodeIds.Count > 0 && !ViewModel.ReadOnly)
        {
            menu.Items.Add(new Separator());
            BuildSelectionContextMenu(menu, ViewModel.CanvasState.SelectedNodeIds.Count);
        }
    }

    private static MenuItem CreateMenuItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static MenuItem CreateMenuItem(string header, Func<Task> action)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) => await action();
        return item;
    }

    private async Task RenameNodeAsync(FlowGraphNode node)
    {
        var dialog = new TextPromptWindow("重命名节点", "节点名称", node.Title);
        var result = await dialog.ShowDialog<string?>(this);
        if (!string.IsNullOrWhiteSpace(result))
            ViewModel.RenameNode(node.Id, result);
    }

    private async void OnCanvasNodeDoubleClicked(object? sender, FlowNodeDoubleClickEventArgs e)
    {
        try
        {
            await ViewModel.OpenNodeSettingsAsync(e.Node, this);
        }
        catch (Exception ex)
        {
            ViewModel.StatusText = $"打开模块设置失败：{ex.Message}";
        }
    }

    private void OnPalettePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel.ReadOnly)
            return;

        if (sender is not Control control || control.DataContext is not FlowPaletteItemViewModel item)
            return;

        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            return;

        _pendingPaletteDrag = item;
        _pendingPaletteDragStart = e.GetPosition(control);
        e.Pointer.Capture(control);
    }

    private async void OnPalettePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pendingPaletteDrag == null || _pendingPaletteDragStart == null)
            return;

        if (sender is not Control control)
            return;

        var pos = e.GetPosition(control);
        var dx = pos.X - _pendingPaletteDragStart.Value.X;
        var dy = pos.Y - _pendingPaletteDragStart.Value.Y;
        if (dx * dx + dy * dy < 36)
            return;

        var item = _pendingPaletteDrag;
        ResetPaletteDrag();
        e.Pointer.Capture(null);

        var data = new DataObject();
        data.Set(FlowEditorDragFormats.NodeType, (int)item.Type);
        await DragDrop.DoDragDrop(e, data, DragDropEffects.Copy);
    }

    private void OnPalettePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        ResetPaletteDrag();
        e.Pointer.Capture(null);
    }

    private void ResetPaletteDrag()
    {
        _pendingPaletteDrag = null;
        _pendingPaletteDragStart = null;
    }
}
