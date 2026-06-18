using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.App.Themes;
using AVisionPro.Core.Settings;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

public partial class ReadPlcVariablesPanel : UserControl
{
    private bool _readOnly;
    private readonly List<PlcRowEditor> _rows = [];
    private StackPanel? _rowsHost;
    private Button? _addButton;
    private Button? _removeButton;
    private Button? _moveUpButton;
    private Button? _moveDownButton;

    public ReadPlcVariablesPanel()
    {
        InitializeComponent();
    }

    public void Initialize(bool readOnly)
    {
        _readOnly = readOnly;
        _rows.Clear();
        RootPanel.Children.Clear();

        RootPanel.Children.Add(new TextBlock
        {
            Text = "读取列表：可添加多项、命名、排序与删除；输出键与名称一致，类型与 PLC 地址数据类型一致。",
            Foreground = AppTheme.TextMutedBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });

        RootPanel.Children.Add(AppControls.CreateTableHeader(BuildHeaderRow()));

        _rowsHost = new StackPanel { Spacing = 4 };
        RootPanel.Children.Add(_rowsHost);

        var buttonRow = AppControls.CreateActionBar();
        _addButton = AppControls.CreateToolButton("＋ 添加", !readOnly);
        _addButton.MinWidth = 88;
        _removeButton = AppControls.CreateToolButton("－ 删除", !readOnly);
        _removeButton.MinWidth = 88;
        _moveUpButton = AppControls.CreateToolButton("↑ 上移", !readOnly);
        _moveUpButton.MinWidth = 88;
        _moveDownButton = AppControls.CreateToolButton("↓ 下移", !readOnly);
        _moveDownButton.MinWidth = 88;
        _addButton.Click += (_, _) => AddRow(FlowReadPlcConfig.CreateDefaultItem());
        _removeButton.Click += (_, _) => RemoveSelectedRow();
        _moveUpButton.Click += (_, _) => MoveSelectedRow(-1);
        _moveDownButton.Click += (_, _) => MoveSelectedRow(1);
        buttonRow.Children.Add(_addButton);
        buttonRow.Children.Add(_removeButton);
        buttonRow.Children.Add(_moveUpButton);
        buttonRow.Children.Add(_moveDownButton);
        RootPanel.Children.Add(buttonRow);
    }

    public void LoadFromConfig(JsonObject config)
    {
        if (_rowsHost == null)
            return;

        _rowsHost.Children.Clear();
        _rows.Clear();

        FlowReadPlcConfig.MigrateLegacy(config);
        var items = FlowReadPlcConfig.GetReadItems(config);
        if (items.Count == 0)
        {
            AddRow(FlowReadPlcConfig.CreateDefaultItem());
            return;
        }

        foreach (var item in items)
            AddRow(item);
    }

    public void SaveToConfig(JsonObject config)
    {
        FlowReadPlcConfig.SetReadItems(config, CollectItems());
    }

    public bool Validate(out string? error)
    {
        error = null;
        var variableIds = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var validRows = 0;

        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var variableId = GetComboValue(row.VariableCombo);
            if (string.IsNullOrEmpty(variableId))
                continue;

            validRows++;
            if (!variableIds.Add(variableId))
            {
                error = $"第 {i + 1} 行：PLC 变量重复";
                return false;
            }

            if (AppSettings.Instance.FindPlcVariable(variableId) == null)
            {
                error = $"第 {i + 1} 行：PLC 变量无效";
                return false;
            }

            var name = row.NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                error = $"第 {i + 1} 行：请填写名称";
                return false;
            }

            if (!names.Add(name))
            {
                error = $"第 {i + 1} 行：名称重复（输出键与名称相同）";
                return false;
            }
        }

        if (validRows == 0)
        {
            error = "请至少添加一条读取项";
            return false;
        }

        return true;
    }

    private List<FlowReadPlcItem> CollectItems()
    {
        var items = new List<FlowReadPlcItem>();
        foreach (var row in _rows)
        {
            var variableId = GetComboValue(row.VariableCombo);
            if (string.IsNullOrEmpty(variableId))
                continue;

            var name = row.NameBox.Text?.Trim() ?? string.Empty;
            items.Add(new FlowReadPlcItem
            {
                OutputKey = name,
                Name = name,
                VariableId = variableId,
            });
        }

        return items;
    }

    private void AddRow(FlowReadPlcItem item)
    {
        if (_rowsHost == null)
            return;

        var row = new PlcRowEditor
        {
            NameBox = CreateTextBox(item.Name),
            VariableCombo = CreatePlcCombo(item.VariableId),
            TypeLabel = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = AppTheme.TextSecondaryBrush,
                FontSize = 11,
            },
            RowBorder = new Border
            {
                Background = AppTheme.InputBackgroundBrush,
                BorderBrush = AppTheme.BorderSubtleBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 4),
            },
        };

        row.RowBorder.PointerPressed += (_, e) =>
        {
            SelectRow(row);
            e.Handled = true;
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("120,*,64"),
        };
        Grid.SetColumn(row.NameBox, 0);
        Grid.SetColumn(row.VariableCombo, 1);
        Grid.SetColumn(row.TypeLabel, 2);
        grid.Children.Add(row.NameBox);
        grid.Children.Add(row.VariableCombo);
        grid.Children.Add(row.TypeLabel);
        row.RowBorder.Child = grid;

        _rows.Add(row);
        _rowsHost.Children.Add(row.RowBorder);
        RefreshRows();
        SelectRow(row);
    }

    private void RemoveSelectedRow()
    {
        if (_readOnly || _rowsHost == null)
            return;

        var selected = _rows.FirstOrDefault(row => row.IsSelected);
        if (selected == null)
            return;

        _rowsHost.Children.Remove(selected.RowBorder);
        _rows.Remove(selected);
        RefreshRows();

        if (_rows.Count == 0)
            AddRow(FlowReadPlcConfig.CreateDefaultItem());
    }

    private void MoveSelectedRow(int delta)
    {
        if (_readOnly || _rowsHost == null)
            return;

        var selected = _rows.FirstOrDefault(row => row.IsSelected);
        if (selected == null)
            return;

        var index = _rows.IndexOf(selected);
        var target = index + delta;
        if (target < 0 || target >= _rows.Count)
            return;

        _rows.RemoveAt(index);
        _rows.Insert(target, selected);
        _rowsHost.Children.Remove(selected.RowBorder);
        _rowsHost.Children.Insert(target, selected.RowBorder);
        RefreshRows();
        SelectRow(selected);
    }

    private void RefreshRows()
    {
        foreach (var row in _rows)
            RefreshRowType(row);
    }

    private void SelectRow(PlcRowEditor editor)
    {
        foreach (var row in _rows)
        {
            row.IsSelected = ReferenceEquals(row, editor);
            row.RowBorder.BorderBrush = row.IsSelected
                ? Brush.Parse("#4a90c8")
                : Brush.Parse("#2a3848");
        }
    }

    private static void RefreshRowType(PlcRowEditor row)
    {
        var variableId = GetComboValue(row.VariableCombo);
        if (string.IsNullOrEmpty(variableId))
        {
            row.TypeLabel.Text = "—";
            return;
        }

        row.TypeLabel.Text = FlowReadPlcConfig.PlcDataTypeNameForVariable(variableId);
    }

    private static Grid BuildHeaderRow()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("120,*,64"),
            Margin = new Thickness(0, 4, 0, 4),
        };
        var nameHeader = MakeHeader("名称 / 输出键");
        var plcHeader = MakeHeader("PLC 变量");
        var typeHeader = MakeHeader("类型");
        Grid.SetColumn(plcHeader, 1);
        Grid.SetColumn(typeHeader, 2);
        grid.Children.Add(nameHeader);
        grid.Children.Add(plcHeader);
        grid.Children.Add(typeHeader);
        return grid;
    }

    private static TextBlock MakeHeader(string text) => new()
    {
        Text = text,
        Classes = { "app-col-header" },
        FontSize = 11,
    };

    private TextBox CreateTextBox(string text) => new()
    {
        Text = text,
        IsEnabled = !_readOnly,
    };

    private ComboBox CreatePlcCombo(string selectedId)
    {
        var combo = new ComboBox { IsEnabled = !_readOnly };
        SetComboItems(combo, BuildPlcItems(selectedId), selectedId);
        combo.SelectionChanged += (_, _) =>
        {
            var row = _rows.FirstOrDefault(item => item.VariableCombo == combo);
            if (row == null)
                return;

            RefreshRowType(row);
            if (string.IsNullOrWhiteSpace(row.NameBox.Text)
                || row.NameBox.Text.StartsWith("读取项", StringComparison.Ordinal))
            {
                var variableId = GetComboValue(combo);
                if (!string.IsNullOrEmpty(variableId))
                {
                    var entry = AppSettings.Instance.FindPlcVariable(variableId);
                    if (entry != null)
                        row.NameBox.Text = entry.Name;
                }
            }
        };
        return combo;
    }

    private static List<(string Label, string Value)> BuildPlcItems(string selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择 PLC 变量）", string.Empty) };
        foreach (var entry in AppSettings.Instance.PlcVariables)
            items.Add(($"{entry.Name} (DB{entry.DbNumber}.{entry.Offset})", entry.Id));

        if (!string.IsNullOrEmpty(selectedId) && items.All(item => item.Value != selectedId))
            items.Add(($"(已删除) {selectedId}", selectedId));

        return items;
    }

    private static void SetComboItems(ComboBox combo, IReadOnlyList<(string Label, string Value)> items, string selectedValue)
    {
        combo.Tag = items;
        combo.ItemsSource = items.Select(item => item.Label).ToArray();
        var index = items.ToList().FindIndex(item => item.Value == selectedValue);
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    private static string GetComboValue(ComboBox combo)
    {
        if (combo.Tag is not IReadOnlyList<(string Label, string Value)> items)
            return string.Empty;
        if (combo.SelectedIndex >= 0 && combo.SelectedIndex < items.Count)
            return items[combo.SelectedIndex].Value;
        return string.Empty;
    }

    private sealed class PlcRowEditor
    {
        public Border RowBorder { get; set; } = null!;
        public TextBox NameBox { get; set; } = null!;
        public ComboBox VariableCombo { get; set; } = null!;
        public TextBlock TypeLabel { get; set; } = null!;
        public bool IsSelected { get; set; }
    }
}
