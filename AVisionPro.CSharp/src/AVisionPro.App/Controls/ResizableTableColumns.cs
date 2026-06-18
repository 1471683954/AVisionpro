using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.App.Themes;

namespace AVisionPro.App.Controls;

/// <summary>像素列宽 + 表头拖动调整，相邻两列间传递宽度。</summary>
public sealed class ResizableTableColumns
{
    private const double SplitterWidth = 6;

    private readonly double _minColumnWidth;
    private readonly double _rowMinHeight;
    private readonly double[] _columnWidths;
    private readonly List<Grid> _rowGrids = [];
    private Control? _contentRoot;
    private Panel? _rowsHost;

    public Grid Header { get; }

    public ResizableTableColumns(
        IReadOnlyList<string> headers,
        double[] initialPixelWidths,
        double headerMinHeight = 28,
        double rowMinHeight = 32,
        double minColumnWidth = 36)
    {
        if (headers.Count != initialPixelWidths.Length)
            throw new ArgumentException("表头数量与列宽数量不一致。");

        _minColumnWidth = minColumnWidth;
        _rowMinHeight = rowMinHeight;
        _columnWidths = initialPixelWidths.ToArray();
        Header = BuildHeader(headers, headerMinHeight);
    }

    public Border CreateRowHost(int rowIndex, IBrush? zebraBrush = null)
    {
        var grid = CreateDataRowGrid();
        _rowGrids.Add(grid);
        return new Border
        {
            Background = rowIndex % 2 == 0
                ? Brushes.Transparent
                : zebraBrush ?? Brush.Parse(AppTheme.TableZebra),
            BorderBrush = AppTheme.BorderSubtleBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid,
        };
    }

    public void RemoveRowHost(Control rowHost)
    {
        if (rowHost is Border { Child: Grid grid })
            _rowGrids.Remove(grid);
    }

    public void AttachContentRoot(Control contentRoot, Panel rowsHost)
    {
        _contentRoot = contentRoot;
        _rowsHost = rowsHost;
    }

    public void ClearRowHosts() => _rowGrids.Clear();

    public void SyncContentWidth()
    {
        var width = TotalWidth;
        if (_contentRoot != null)
            _contentRoot.MinWidth = width;
        Header.MinWidth = width;
        if (_rowsHost != null)
            _rowsHost.MinWidth = width;
        foreach (var rowGrid in _rowGrids)
            rowGrid.MinWidth = width;
    }

    public double TotalWidth
    {
        get
        {
            var splitters = Math.Max(0, _columnWidths.Length - 1);
            return _columnWidths.Sum() + splitters * SplitterWidth;
        }
    }

    public static Grid GetRowGrid(Control rowHost) =>
        rowHost is Border { Child: Grid grid }
            ? grid
            : throw new InvalidOperationException("行容器无效。");

    public static void AddRowCell(Grid grid, int column, Control control)
    {
        control.Margin = new Thickness(2, 1);
        control.HorizontalAlignment = HorizontalAlignment.Stretch;
        control.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    public static TextBlock CreateEllipsisCell(
        string text,
        bool isHeader = false,
        double fontSize = 12,
        FontWeight? fontWeight = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = fontSize,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = isHeader
                ? AppTheme.TextMutedBrush
                : AppTheme.TextPrimaryBrush,
            FontWeight = fontWeight ?? (isHeader ? FontWeight.SemiBold : FontWeight.Normal),
        };
        ToolTip.SetTip(block, text);
        return block;
    }

    private Grid BuildHeader(IReadOnlyList<string> headers, double headerMinHeight)
    {
        var columnCount = headers.Count;
        var grid = new Grid
        {
            Background = AppTheme.ToolbarBrush,
            MinHeight = headerMinHeight,
        };

        for (var i = 0; i < columnCount; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(ToGridLength(_columnWidths[i]))
            {
                MinWidth = _minColumnWidth,
            });

            if (i < columnCount - 1)
                grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SplitterWidth)));
        }

        for (var i = 0; i < columnCount; i++)
        {
            var cell = CreateEllipsisCell(headers[i], isHeader: true);
            Grid.SetColumn(cell, i * 2);
            grid.Children.Add(cell);
        }

        for (var i = 0; i < columnCount - 1; i++)
        {
            var thumb = CreateColumnResizeThumb(i);
            Grid.SetColumn(thumb, i * 2 + 1);
            grid.Children.Add(thumb);
        }

        return grid;
    }

    private Grid CreateDataRowGrid()
    {
        var grid = new Grid { MinHeight = _rowMinHeight };
        for (var i = 0; i < _columnWidths.Length; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(ToGridLength(_columnWidths[i]))
            {
                MinWidth = _minColumnWidth,
            });
        }

        return grid;
    }

    private Thumb CreateColumnResizeThumb(int pairIndex)
    {
        var thumb = new Thumb
        {
            Width = SplitterWidth,
            MinWidth = SplitterWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = Brush.Parse(AppTheme.TableResizeThumb),
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
        };
        ToolTip.SetTip(thumb, "拖动调整列宽");
        thumb.PointerEntered += (_, _) => thumb.Background = AppTheme.AccentHoverBrush;
        thumb.PointerExited += (_, _) => thumb.Background = Brush.Parse(AppTheme.TableResizeThumb);
        thumb.DragDelta += (_, e) => AdjustColumnPair(pairIndex, e.Vector.X);
        return thumb;
    }

    private void AdjustColumnPair(int pairIndex, double deltaX)
    {
        if (Math.Abs(deltaX) < 0.01)
            return;

        var left = pairIndex;
        var right = pairIndex + 1;
        if (left < 0 || right >= _columnWidths.Length)
            return;

        var transfer = deltaX;
        if (transfer > 0)
        {
            var maxGrow = _columnWidths[right] - _minColumnWidth;
            transfer = Math.Min(transfer, maxGrow);
        }
        else
        {
            var maxShrink = _columnWidths[left] - _minColumnWidth;
            transfer = Math.Max(transfer, -maxShrink);
        }

        if (Math.Abs(transfer) < 0.01)
            return;

        _columnWidths[left] += transfer;
        _columnWidths[right] -= transfer;
        ApplyWidths();
    }

    private void ApplyWidths()
    {
        for (var col = 0; col < _columnWidths.Length; col++)
        {
            var width = ToGridLength(_columnWidths[col]);
            Header.ColumnDefinitions[col * 2].Width = width;
        }

        foreach (var rowGrid in _rowGrids)
        {
            for (var col = 0; col < _columnWidths.Length; col++)
                rowGrid.ColumnDefinitions[col].Width = ToGridLength(_columnWidths[col]);
        }

        if (_contentRoot != null)
            SyncContentWidth();
    }

    private GridLength ToGridLength(double pixels) =>
        new(Math.Max(_minColumnWidth, pixels), GridUnitType.Pixel);
}
