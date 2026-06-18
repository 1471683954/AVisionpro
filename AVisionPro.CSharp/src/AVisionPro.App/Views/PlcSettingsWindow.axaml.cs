using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.App.Controls;
using AVisionPro.App.Themes;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;

namespace AVisionPro.App.Views;

public partial class PlcSettingsWindow : Window
{
    private readonly ResizableTableColumns _variableTable = new(
        ["变量名", "DB", "偏移", "长度", "类型", "地址", "当前值"],
        [140, 64, 72, 64, 80, 180, 140],
        headerMinHeight: 28,
        rowMinHeight: 30);

    private readonly StackPanel _variableRowsHost = new() { Spacing = 0 };
    private readonly List<PlcTableRowUi> _tableRows = [];
    private Grid? _tableContentRoot;

    public PlcSettingsWindow(bool editable, PlcClient plc)
    {
        InitializeComponent();
        ViewModel = new PlcSettingsViewModel(AppSettings.Instance, plc, !editable);
        DataContext = ViewModel;
        BuildVariableTable();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.VariableRows.CollectionChanged += OnVariableRowsChanged;
        RebuildVariableRows();
    }

    public PlcSettingsViewModel ViewModel { get; }

    private void BuildVariableTable()
    {
        var rowsScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _variableRowsHost,
        };

        _tableContentRoot = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            Background = AppTheme.InputBackgroundBrush,
        };
        Grid.SetRow(_variableTable.Header, 0);
        _tableContentRoot.Children.Add(_variableTable.Header);
        Grid.SetRow(rowsScroll, 1);
        _tableContentRoot.Children.Add(rowsScroll);

        _variableTable.AttachContentRoot(_tableContentRoot, _variableRowsHost);
        _variableTable.SyncContentWidth();

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _tableContentRoot,
        };
        VariableTableHost.Child = scroll;
    }

    private void OnVariableRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        RebuildVariableRows();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlcSettingsViewModel.SelectedVariable))
            UpdateSelectionVisual();
    }

    private void RebuildVariableRows()
    {
        foreach (var ui in _tableRows)
            ui.Model.PropertyChanged -= OnRowPropertyChanged;

        _variableTable.ClearRowHosts();
        _variableRowsHost.Children.Clear();
        _tableRows.Clear();

        for (var i = 0; i < ViewModel.VariableRows.Count; i++)
            AddVariableRow(ViewModel.VariableRows[i], i);

        if (_tableContentRoot != null)
            _variableTable.SyncContentWidth();

        UpdateSelectionVisual();
    }

    private void AddVariableRow(PlcVariableRowViewModel row, int index)
    {
        var host = _variableTable.CreateRowHost(index);
        var grid = ResizableTableColumns.GetRowGrid(host);
        var cells = new[]
        {
            CreateCell(row.Name),
            CreateCell(row.DbNumber.ToString()),
            CreateCell(row.Offset.ToString()),
            CreateCell(row.ByteSize.ToString()),
            CreateCell(row.TypeDisplay),
            CreateCell(row.AddressText),
            CreateCell(row.CurrentValue),
        };

        for (var col = 0; col < cells.Length; col++)
            ResizableTableColumns.AddRowCell(grid, col, cells[col]);

        host.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
                return;

            ViewModel.SelectedVariable = row;
            e.Handled = true;
        };

        var ui = new PlcTableRowUi(row, host, cells, index);
        row.PropertyChanged += OnRowPropertyChanged;
        _tableRows.Add(ui);
        _variableRowsHost.Children.Add(host);
    }

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not PlcVariableRowViewModel row)
            return;

        var ui = _tableRows.FirstOrDefault(item => ReferenceEquals(item.Model, row));
        if (ui == null)
            return;

        RefreshRowCells(ui);
    }

    private static void RefreshRowCells(PlcTableRowUi ui)
    {
        SetCellText(ui.Cells[0], ui.Model.Name);
        SetCellText(ui.Cells[1], ui.Model.DbNumber.ToString());
        SetCellText(ui.Cells[2], ui.Model.Offset.ToString());
        SetCellText(ui.Cells[3], ui.Model.ByteSize.ToString());
        SetCellText(ui.Cells[4], ui.Model.TypeDisplay);
        SetCellText(ui.Cells[5], ui.Model.AddressText);
        SetCellText(ui.Cells[6], ui.Model.CurrentValue);
    }

    private static TextBlock CreateCell(string text) =>
        ResizableTableColumns.CreateEllipsisCell(text, fontSize: 12);

    private static void SetCellText(TextBlock cell, string text)
    {
        cell.Text = text;
        ToolTip.SetTip(cell, text);
    }

    private void UpdateSelectionVisual()
    {
        foreach (var ui in _tableRows)
        {
            var selected = ReferenceEquals(ui.Model, ViewModel.SelectedVariable);
            ui.Host.BorderBrush = selected
                ? AppTheme.AccentHoverBrush
                : AppTheme.BorderSubtleBrush;
            ui.Host.BorderThickness = selected
                ? new Thickness(1)
                : new Thickness(0, 0, 0, 1);
            ui.Host.Background = selected
                ? AppTheme.SelectionBrush
                : ui.RowIndex % 2 == 0
                    ? Brushes.Transparent
                    : Brush.Parse(AppTheme.TableZebra);
        }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.SaveCommand.Execute(null);
        if (!ViewModel.Accepted)
        {
            if (!string.IsNullOrEmpty(ViewModel.LastSaveError))
                await ShowMessageAsync("保存失败", ViewModel.LastSaveError);
            return;
        }

        Close(ViewModel.Accepted);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.CancelCommand.Execute(null);
        Close(false);
    }

    private async void OnAddVariableClick(object? sender, RoutedEventArgs e)
    {
        var entry = new PlcVariableEntry { Name = ViewModel.CreateUniqueVariableName() };
        var dialog = new PlcVariableEditWindow(
            entry,
            AppSettings.Instance.PlcDbNumber,
            name => ViewModel.ValidateVariableName(name, entry.Id));
        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        var error = ViewModel.AddVariable(dialog.Result);
        if (error != null)
            await ShowMessageAsync("添加失败", error);
    }

    private async void OnEditVariableClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedVariable == null)
        {
            await ShowMessageAsync("提示", "请先选择要编辑的变量");
            return;
        }

        var source = ViewModel.SelectedVariable.Entry;
        var dialog = new PlcVariableEditWindow(
            new PlcVariableEntry
            {
                Id = source.Id,
                Name = source.Name,
                DbNumber = source.DbNumber,
                Offset = source.Offset,
                ByteSize = source.ByteSize,
                DataType = source.DataType,
            },
            AppSettings.Instance.PlcDbNumber,
            name => ViewModel.ValidateVariableName(name, source.Id));

        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        var error = ViewModel.UpdateVariable(dialog.Result);
        if (error != null)
            await ShowMessageAsync("编辑失败", error);
    }

    private async void OnRemoveVariableClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedVariable == null)
        {
            await ShowMessageAsync("提示", "请先选择要删除的变量");
            return;
        }

        var name = ViewModel.SelectedVariable.Name;
        if (await ConfirmAsync($"确定删除变量 \"{name}\" 吗？") != true)
            return;

        var error = ViewModel.RemoveSelectedVariable();
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnMoveVariableUpClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.MoveSelectedVariable(-1);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnMoveVariableDownClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.MoveSelectedVariable(1);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnReadSelectedClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.ReadSelectedVariable(out var value);
        if (error != null)
        {
            await ShowMessageAsync("读取失败", error);
            return;
        }

        if (value != null)
            ViewModel.WriteValue = value;
    }

    private async void OnWriteSelectedClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.WriteSelectedVariable();
        if (error != null)
            await ShowMessageAsync("写入失败", error);
        else if (ViewModel.SelectedVariable != null)
            await ShowMessageAsync("写入成功", $"变量 {ViewModel.SelectedVariable.Name} 已写入");
    }

    private async void OnReadAllClick(object? sender, RoutedEventArgs e)
    {
        var (success, total, error) = ViewModel.ReadAllVariables();
        if (error != null)
        {
            await ShowMessageAsync("读取失败", error);
            return;
        }

        await ShowMessageAsync("读取完成", $"成功读取 {success} / {total} 个变量");
    }

    private async void OnFlowTriggersClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new PlcFlowTriggerWindow(ViewModel.Variables, ViewModel.FlowTriggers, ViewModel.ReadOnly);
        if (await dialog.ShowDialog<bool?>(this) != true || ViewModel.ReadOnly)
            return;

        ViewModel.SaveFlowTriggers(dialog.ViewModel.Triggers.ToList());
    }

    private async Task<bool?> ConfirmAsync(string message)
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
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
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

        return await dialog.ShowDialog<bool?>(this);
    }

    private async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                    new Button
                    {
                        Content = "确定",
                        HorizontalAlignment = HorizontalAlignment.Right,
                        MinWidth = 72,
                    },
                },
            },
        };

        if (dialog.Content is StackPanel panel && panel.Children[^1] is Button okButton)
            okButton.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(this);
    }

    private sealed class PlcTableRowUi(PlcVariableRowViewModel model, Border host, TextBlock[] cells, int rowIndex)
    {
        public PlcVariableRowViewModel Model { get; } = model;
        public Border Host { get; } = host;
        public TextBlock[] Cells { get; } = cells;
        public int RowIndex { get; } = rowIndex;
    }
}
