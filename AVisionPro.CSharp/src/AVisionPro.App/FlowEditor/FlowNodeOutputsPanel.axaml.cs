using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

public partial class FlowNodeOutputsPanel : UserControl
{
    private FlowGraphNode? _node;
    private string _flowId = string.Empty;
    private bool _readOnly;
    private readonly List<RegisteredRowEditor> _registeredRows = [];
    private StackPanel? _discoveredPanel;
    private StackPanel? _registeredPanel;
    private TextBlock? _discoveredHint;

    public FlowNodeOutputsPanel()
    {
        InitializeComponent();
    }

    public void Initialize(FlowGraphNode node, string flowId, bool readOnly)
    {
        _node = node;
        _flowId = flowId;
        _readOnly = readOnly;
        BuildLayout();
    }

    public void LoadFromConfig(JsonObject config)
    {
        var nodeType = _node?.NodeType ?? FlowNodeType.Delay;
        FlowNodeOutputCollection.EnsureDefaultOutputs(config, nodeType);
        FlowNodeOutputCollection.SyncOutputTypesFromTemplate(config, nodeType);
        RebuildRegisteredRows(config);
        RefreshDiscovered();
    }

    public void SaveToConfig(JsonObject config)
    {
        var nodeType = _node?.NodeType ?? FlowNodeType.Delay;
        var entries = _registeredRows
            .Select(row => new FlowDeclaredOutputEntry
            {
                Key = row.KeyText.Text?.Trim() ?? string.Empty,
                Label = row.LabelText.Text?.Trim() ?? string.Empty,
                SourceKey = row.SourceKey,
                ValueType = FlowNodeOutputCollection.OutputPortValueTypeForSourceKey(nodeType, row.SourceKey),
            })
            .Where(entry => !string.IsNullOrEmpty(entry.Key) && !string.IsNullOrEmpty(entry.SourceKey))
            .ToList();

        FlowNodeOutputCollection.SaveOutputsToConfig(config, nodeType, entries);
    }

    public bool ValidateOutputs(out string? errorMessage)
    {
        errorMessage = null;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in _registeredRows)
        {
            var key = row.KeyText.Text?.Trim() ?? string.Empty;
            var label = row.LabelText.Text?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(key))
            {
                errorMessage = "输出集合中存在空的输出键";
                return false;
            }

            if (!keys.Add(key))
            {
                errorMessage = $"输出键重复: {key}";
                return false;
            }

            if (string.IsNullOrEmpty(label))
            {
                errorMessage = $"输出 {key} 缺少显示名称";
                return false;
            }
        }

        return true;
    }

    public void RefreshDiscovered()
    {
        if (_discoveredPanel == null || _discoveredHint == null || _node == null)
            return;

        _discoveredPanel.Children.Clear();
        var outputs = FlowRunnerManager.Instance.RunnerForFlow(_flowId)?.NodeOutputs(_node.Id);
        if (outputs == null || outputs.Count == 0)
        {
            _discoveredHint.Text = "暂无运行结果。点击「运行」后此处会显示可登记的输出字段。";
            return;
        }

        _discoveredHint.Text = "以下为上次运行产生的字段。仅模块预定义的输出可加入集合（类型由模块定义）。";
        var registeredSourceKeys = _registeredRows.Select(row => row.SourceKey).ToHashSet(StringComparer.Ordinal);
        foreach (var property in outputs)
        {
            var sourceKey = property.Key;
            var preview = property.Value?.ToString() ?? string.Empty;
            if (string.IsNullOrEmpty(sourceKey))
                continue;

            if (!FlowNodeOutputCollection.IsKnownOutputSourceKey(_node.NodeType, sourceKey))
                continue;

            var typeName = FlowNodeInputBinding.FlowPortValueTypeName(
                FlowNodeOutputCollection.OutputPortValueTypeForSourceKey(_node.NodeType, sourceKey));
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(0, 2, 0, 2),
            };
            row.Children.Add(new TextBlock
            {
                Text = $"{sourceKey} ({typeName}) = {TruncatePreview(preview)}",
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush.Parse(registeredSourceKeys.Contains(sourceKey) ? "#6a7a88" : "#d0dce8"),
            });

            if (!registeredSourceKeys.Contains(sourceKey) && !_readOnly)
            {
                var addButton = new Button
                {
                    Content = "加入输出",
                    MinWidth = 72,
                    Margin = new Thickness(8, 0, 0, 0),
                    Background = Brush.Parse("#2d4a62"),
                    Foreground = Brushes.White,
                    BorderBrush = Brush.Parse("#3d6a88"),
                };
                addButton.Click += (_, _) => OnAddDiscovered(sourceKey);
                Grid.SetColumn(addButton, 1);
                row.Children.Add(addButton);
            }
            else if (registeredSourceKeys.Contains(sourceKey))
            {
                var addedLabel = new TextBlock
                {
                    Text = "已登记",
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                    Foreground = Brush.Parse("#6a8a6a"),
                };
                Grid.SetColumn(addedLabel, 1);
                row.Children.Add(addedLabel);
            }

            _discoveredPanel.Children.Add(row);
        }
    }

    private void OnAddDiscovered(string sourceKey)
    {
        if (_readOnly || _node == null)
            return;

        var config = new JsonObject();
        SaveToConfig(config);
        FlowNodeOutputCollection.AddOutputEntry(config, _node.NodeType, sourceKey);
        RebuildRegisteredRows(config);
        RefreshDiscovered();
    }

    private void RebuildRegisteredRows(JsonObject config)
    {
        _registeredRows.Clear();
        if (_registeredPanel == null)
            return;

        _registeredPanel.Children.Clear();
        var entries = FlowNodeOutputCollection.GetDeclaredOutputEntries(config, _node?.NodeType ?? FlowNodeType.Delay);
        if (entries.Count == 0)
        {
            _registeredPanel.Children.Add(new TextBlock
            {
                Text = "尚未登记输出。运行模块后从上方发现区加入，或保存时自动使用默认模板。",
                Foreground = Brush.Parse("#8a9aaa"),
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var entry in entries)
            _registeredPanel.Children.Add(CreateRegisteredRow(entry));
    }

    private Control CreateRegisteredRow(FlowDeclaredOutputEntry entry)
    {
        var rowEditor = new RegisteredRowEditor
        {
            SourceKey = entry.SourceKey,
            ValueType = entry.ValueType,
        };
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("90,*,70,80,Auto"),
            Margin = new Thickness(0, 4, 0, 4),
        };

        rowEditor.KeyText = new TextBox
        {
            Text = entry.Key,
            IsReadOnly = _readOnly,
            Watermark = "输出键",
        };
        rowEditor.LabelText = new TextBox
        {
            Text = entry.Label,
            IsReadOnly = _readOnly,
            Watermark = "显示名",
        };

        grid.Children.Add(CreateHeaderCell("键", rowEditor.KeyText, 0));
        grid.Children.Add(CreateHeaderCell("名称", rowEditor.LabelText, 1));
        grid.Children.Add(CreateHeaderCell("类型", new TextBlock
        {
            Text = FlowNodeInputBinding.FlowPortValueTypeName(entry.ValueType),
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#9ab0c4"),
        }, 2));
        grid.Children.Add(new TextBlock
        {
            Text = entry.SourceKey,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#8a9aaa"),
            Margin = new Thickness(4, 0, 0, 0),
        });
        Grid.SetColumn(grid.Children[^1], 3);

        if (!_readOnly)
        {
            var deleteButton = new Button
            {
                Content = "删除",
                MinWidth = 56,
                Margin = new Thickness(4, 0, 0, 0),
                Background = Brush.Parse("#4a3038"),
                Foreground = Brush.Parse("#f0c8c8"),
                BorderBrush = Brush.Parse("#6a4048"),
            };
            deleteButton.Click += (_, _) =>
            {
                _registeredRows.Remove(rowEditor);
                if (_registeredPanel != null)
                    _registeredPanel.Children.Remove(grid);
                RefreshDiscovered();
            };
            Grid.SetColumn(deleteButton, 4);
            grid.Children.Add(deleteButton);
        }

        _registeredRows.Add(rowEditor);
        return grid;
    }

    private static Control CreateHeaderCell(string header, Control control, int column)
    {
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(new TextBlock
        {
            Text = header,
            FontSize = 11,
            Foreground = Brush.Parse("#7a8a98"),
        });
        panel.Children.Add(control);
        Grid.SetColumn(panel, column);
        return panel;
    }

    private void BuildLayout()
    {
        RootPanel.Children.Clear();
        RootPanel.Children.Add(new TextBlock
        {
            Text = "输出集合",
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#e8f0f8"),
        });
        RootPanel.Children.Add(new TextBlock
        {
            Text = "仅已登记的输出可供下游模块绑定。输出类型由模块定义，不可修改。",
            Foreground = Brush.Parse("#8a9aaa"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });

        _discoveredHint = new TextBlock
        {
            Text = "暂无运行结果。",
            Foreground = Brush.Parse("#8a9aaa"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
        };
        RootPanel.Children.Add(_discoveredHint);
        _discoveredPanel = new StackPanel { Spacing = 4 };
        RootPanel.Children.Add(_discoveredPanel);

        RootPanel.Children.Add(new TextBlock
        {
            Text = "已登记输出",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brush.Parse("#d8e4f0"),
            Margin = new Thickness(0, 8, 0, 0),
        });
        _registeredPanel = new StackPanel { Spacing = 4 };
        RootPanel.Children.Add(_registeredPanel);
    }

    private static string TruncatePreview(string value) =>
        value.Length <= 80 ? value : value[..77] + "...";

    private sealed class RegisteredRowEditor
    {
        public string SourceKey { get; init; } = string.Empty;
        public FlowPortValueType ValueType { get; init; }
        public TextBox KeyText { get; set; } = null!;
        public TextBox LabelText { get; set; } = null!;
    }
}
