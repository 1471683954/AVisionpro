using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.App.Themes;
using AVisionPro.Core.Flow;

namespace AVisionPro.App.FlowEditor;

public partial class BranchConditionsPanel : UserControl
{
    private static readonly (string Label, string Value)[] OperatorItems =
    [
        ("==", "=="),
        ("!=", "!="),
        (">", ">"),
        ("<", "<"),
    ];

    private FlowGraphNode? _node;
    private FlowCanvasState? _state;
    private bool _readOnly;
    private readonly List<BranchRowEditor> _rows = [];
    private Button? _addButton;
    private Button? _removeButton;

    public BranchConditionsPanel()
    {
        InitializeComponent();
    }

    public void Initialize(FlowGraphNode node, FlowCanvasState state, bool readOnly)
    {
        _node = node;
        _state = state;
        _readOnly = readOnly;
        _rows.Clear();
        RootPanel.Children.Clear();

        RootPanel.Children.Add(new TextBlock
        {
            Text = "按条件匹配分支：序号与连线上数字对应。输入源限上游「读 PLC / 读视觉变量（非 mat）」模块。",
            Foreground = AppTheme.TextMutedBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });

        RootPanel.Children.Add(AppControls.CreateTableHeader(BuildHeaderRow()));

        var rowsHost = new StackPanel { Spacing = 4 };
        RootPanel.Children.Add(rowsHost);

        var buttonRow = AppControls.CreateActionBar();
        _addButton = AppControls.CreateToolButton("＋ 添加条件", !readOnly);
        _addButton.MinWidth = 108;
        _removeButton = AppControls.CreateToolButton("－ 删除选中", !readOnly);
        _removeButton.MinWidth = 108;
        _addButton.Click += (_, _) => AddRow(FlowNodeConfigDefaults.CreateBranchEntry($"分支{_rows.Count + 1}"));
        _removeButton.Click += (_, _) => RemoveSelectedRow();
        buttonRow.Children.Add(_addButton);
        buttonRow.Children.Add(_removeButton);
        RootPanel.Children.Add(buttonRow);

        RootPanel.Tag = rowsHost;
    }

    public void LoadFromConfig(JsonObject config)
    {
        if (_node == null || _state == null || RootPanel.Tag is not StackPanel rowsHost)
            return;

        rowsHost.Children.Clear();
        _rows.Clear();

        var branches = config["branches"] as JsonArray;
        if (branches == null || branches.Count == 0)
        {
            AddRow(FlowNodeConfigDefaults.CreateBranchEntry("分支1"));
            return;
        }

        foreach (var value in branches)
        {
            if (value is JsonObject entry)
                AddRow(entry);
        }
    }

    public void SaveToConfig(JsonObject config)
    {
        var branches = new JsonArray();
        foreach (var row in _rows)
        {
            branches.Add(new JsonObject
            {
                ["name"] = row.NameBox.Text?.Trim() ?? string.Empty,
                ["sourceNodeId"] = GetComboValue(row.SourceCombo),
                ["operator"] = GetComboValue(row.OperatorCombo),
                ["compareValue"] = row.CompareBox.Text?.Trim() ?? string.Empty,
                ["flowId"] = string.Empty,
            });
        }

        config["branches"] = branches;
    }

    public bool ApplyBranchConnections(out string? error)
    {
        error = null;
        if (_node == null || _state == null || _readOnly)
            return true;

        for (var row = 0; row < _rows.Count; row++)
        {
            var targetId = GetComboValue(_rows[row].TargetCombo);
            if (!string.IsNullOrEmpty(targetId) && !_state.SetBranchConnectionAt(_node.Id, row, targetId, out var reason))
            {
                error = reason ?? $"分支 {row + 1} 连线失败";
                return false;
            }

            if (string.IsNullOrEmpty(targetId))
                _state.RemoveBranchConnectionAt(_node.Id, row);
        }

        _state.TrimBranchConnectionsToRowCount(_node.Id, _rows.Count);
        return true;
    }

    public bool Validate(out string? error)
    {
        error = null;
        if (_rows.Count == 0)
        {
            error = "请至少添加一条分支条件";
            return false;
        }

        for (var i = 0; i < _rows.Count; i++)
        {
            if (string.IsNullOrEmpty(GetComboValue(_rows[i].SourceCombo)))
            {
                error = $"分支 {i + 1}：请选择输入源";
                return false;
            }
        }

        return true;
    }

    private void AddRow(JsonObject entry)
    {
        if (_node == null || _state == null || RootPanel.Tag is not StackPanel rowsHost)
            return;

        var rowIndex = _rows.Count;
        var editor = new BranchRowEditor
        {
            IndexText = new TextBlock
            {
                Text = (rowIndex + 1).ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = AppTheme.TextMutedBrush,
            },
            NameBox = CreateTextBox(entry["name"]?.ToString() ?? $"分支{rowIndex + 1}"),
            SourceCombo = CreateCombo(),
            OperatorCombo = CreateCombo(),
            CompareBox = CreateTextBox(entry["compareValue"]?.ToString() ?? "1"),
            TargetCombo = CreateCombo(),
            RowBorder = new Border
            {
                Background = AppTheme.InputBackgroundBrush,
                BorderBrush = AppTheme.BorderSubtleBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 4),
            },
        };

        ToolTip.SetTip(editor.IndexText, $"与连线上数字 {rowIndex + 1} 对应");

        PopulateSourceCombo(editor.SourceCombo, entry["sourceNodeId"]?.ToString());
        SetComboItems(editor.OperatorCombo, OperatorItems, entry["operator"]?.ToString() ?? "==");
        RefreshTargetCombo(editor, rowIndex, GetCurrentTargetId(rowIndex));

        editor.RowBorder.PointerPressed += (_, e) =>
        {
            SelectRow(editor);
            e.Handled = true;
        };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("36,88,*,52,72,120"),
        };
        Grid.SetColumn(editor.IndexText, 0);
        Grid.SetColumn(editor.NameBox, 1);
        Grid.SetColumn(editor.SourceCombo, 2);
        Grid.SetColumn(editor.OperatorCombo, 3);
        Grid.SetColumn(editor.CompareBox, 4);
        Grid.SetColumn(editor.TargetCombo, 5);
        grid.Children.Add(editor.IndexText);
        grid.Children.Add(editor.NameBox);
        grid.Children.Add(editor.SourceCombo);
        grid.Children.Add(editor.OperatorCombo);
        grid.Children.Add(editor.CompareBox);
        grid.Children.Add(editor.TargetCombo);
        editor.RowBorder.Child = grid;

        _rows.Add(editor);
        rowsHost.Children.Add(editor.RowBorder);
        SelectRow(editor);
    }

    private void RemoveSelectedRow()
    {
        if (_readOnly || _node == null || _state == null || RootPanel.Tag is not StackPanel rowsHost)
            return;

        var selected = _rows.FirstOrDefault(row => row.IsSelected);
        if (selected == null)
            return;

        var rowIndex = _rows.IndexOf(selected);
        _state.RemoveBranchRow(_node.Id, rowIndex);
        rowsHost.Children.Remove(selected.RowBorder);
        _rows.Remove(selected);
        ReindexRows();

        if (_rows.Count == 0)
            AddRow(FlowNodeConfigDefaults.CreateBranchEntry("分支1"));
    }

    private void ReindexRows()
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].IndexText.Text = (i + 1).ToString();
            ToolTip.SetTip(_rows[i].IndexText, $"与连线上数字 {i + 1} 对应");
            RefreshTargetCombo(_rows[i], i, GetComboValue(_rows[i].TargetCombo));
        }
    }

    private void SelectRow(BranchRowEditor editor)
    {
        foreach (var row in _rows)
        {
            row.IsSelected = ReferenceEquals(row, editor);
            row.RowBorder.BorderBrush = row.IsSelected
                ? AppTheme.AccentHoverBrush
                : AppTheme.BorderSubtleBrush;
        }
    }

    private string? GetCurrentTargetId(int rowIndex)
    {
        if (_node == null || _state == null)
            return null;
        return _state.GetBranchConnectionTarget(_node.Id, rowIndex);
    }

    private void RefreshTargetCombo(BranchRowEditor editor, int rowIndex, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（未连接）", string.Empty) };
        if (_node == null || _state == null)
        {
            SetComboItems(editor.TargetCombo, items, selectedId ?? string.Empty);
            return;
        }

        var connected = _state.GetBranchConnectionTarget(_node.Id, rowIndex);
        if (!string.IsNullOrEmpty(connected))
        {
            var node = _state.FindNode(connected);
            if (node != null)
                items.Add(($"{FlowNodeTypeNames.GetName(node.NodeType)} · {node.Title}", node.Id));
        }

        foreach (var targetId in _state.GetBranchConnectionTargets(_node.Id))
        {
            if (items.Any(item => item.Value == targetId))
                continue;
            var node = _state.FindNode(targetId);
            if (node != null)
                items.Add(($"{FlowNodeTypeNames.GetName(node.NodeType)} · {node.Title}", node.Id));
        }

        if (!string.IsNullOrEmpty(selectedId) && items.All(item => item.Value != selectedId))
        {
            var saved = _state.FindNode(selectedId);
            var label = saved == null
                ? selectedId
                : $"{FlowNodeTypeNames.GetName(saved.NodeType)} · {saved.Title} (已断开)";
            items.Add((label, selectedId));
        }

        SetComboItems(editor.TargetCombo, items, selectedId ?? connected ?? string.Empty);
        editor.TargetCombo.IsEnabled = !_readOnly && items.Count > 1;
    }

    private void PopulateSourceCombo(ComboBox combo, string? selectedId)
    {
        var items = new List<(string Label, string Value)> { ("（请选择输入源）", string.Empty) };
        if (_node != null && _state != null)
        {
            foreach (var node in _state.PredecessorNodes(_node.Id))
            {
                if (node.NodeType == FlowNodeType.ReadPlc)
                {
                    items.Add(($"读 PLC · {node.Title}", node.Id));
                    continue;
                }

                if (node.NodeType == FlowNodeType.ReadVisionVar
                    && !FlowNodeConfigDefaults.IsMatReadVisionVarConfig(node.Config))
                {
                    items.Add(($"读视觉变量 · {node.Title}", node.Id));
                }
            }
        }

        if (!string.IsNullOrEmpty(selectedId) && items.All(item => item.Value != selectedId))
        {
            var saved = _state?.FindNode(selectedId);
            var label = saved == null
                ? selectedId
                : $"{FlowNodeTypeNames.GetName(saved.NodeType)} · {saved.Title} (非上游)";
            items.Add((label, selectedId));
        }

        SetComboItems(combo, items, selectedId ?? string.Empty);
    }

    private static Grid BuildHeaderRow()
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("36,88,*,52,72,120"),
            Margin = new Thickness(0, 0, 0, 2),
        };
        AddHeader(grid, 0, "序号");
        AddHeader(grid, 1, "名称");
        AddHeader(grid, 2, "输入源");
        AddHeader(grid, 3, "运算符");
        AddHeader(grid, 4, "比较值");
        AddHeader(grid, 5, "下游模块");
        return grid;
    }

    private static void AddHeader(Grid grid, int column, string text)
    {
        grid.Children.Add(new TextBlock
        {
            Text = text,
            Classes = { "app-col-header" },
            FontSize = 11,
        });
        Grid.SetColumn(grid.Children[^1], column);
    }

    private TextBox CreateTextBox(string value) => new()
    {
        Text = value,
        IsReadOnly = _readOnly,
        MinHeight = 30,
    };

    private ComboBox CreateCombo() => new()
    {
        MinHeight = 30,
        IsEnabled = !_readOnly,
    };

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

    private sealed class BranchRowEditor
    {
        public required TextBlock IndexText { get; init; }
        public required TextBox NameBox { get; init; }
        public required ComboBox SourceCombo { get; init; }
        public required ComboBox OperatorCombo { get; init; }
        public required TextBox CompareBox { get; init; }
        public required ComboBox TargetCombo { get; init; }
        public required Border RowBorder { get; init; }
        public bool IsSelected { get; set; }
    }
}
