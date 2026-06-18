using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;

namespace AVisionPro.App.FlowEditor;

/// <summary>在设置窗中生成可绑定输入行，每行使用统一的 <see cref="FlowBindableInputControl"/>。</summary>
public sealed class FlowNodeBindableFieldsBuilder
{
    private readonly List<BindableRow> _rows = [];
    private FlowGraphNode? _node;
    private Window? _owner;

    public void Build(
        Panel container,
        Window owner,
        FlowGraphNode node,
        FlowCanvasState state,
        bool readOnly,
        JsonObject config)
    {
        Clear();
        _node = node;
        _owner = owner;

        FlowNodeInputBinding.MigrateLegacyInputBindings(node.NodeType, config);
        foreach (var port in FlowNodeInputBinding.BindableInputPorts(config, node.NodeType))
        {
            var row = new BindableRow
            {
                Port = port,
                Control = new FlowBindableInputControl(),
            };
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("110,*"),
                Margin = new Thickness(0, 4, 0, 0),
            };
            grid.Children.Add(new TextBlock
            {
                Text = FlowNodeInputBinding.FormatPortLabel(port),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush.Parse("#b8c9d9"),
            });

            row.Control.Load(owner, node, state, readOnly, port, config);
            Grid.SetColumn(row.Control, 1);
            grid.Children.Add(row.Control);

            container.Children.Add(grid);
            _rows.Add(row);
        }
    }

    public void Clear()
    {
        _rows.Clear();
        _node = null;
        _owner = null;
    }

    public void ApplyTo(JsonObject config)
    {
        if (_node == null)
            return;

        foreach (var row in _rows)
            row.Control.ApplyTo(config, row.Port.Key);

        if (_node.NodeType is FlowNodeType.WritePlc or FlowNodeType.WriteVisionVar)
            config.Remove("value");
        if (_node.NodeType == FlowNodeType.Delay)
            config.Remove("delayMs");
        if (_node.NodeType is FlowNodeType.ConvertAngle or FlowNodeType.HomeAngle)
        {
            config.Remove("angle");
            config.Remove("sourceNodeId");
        }
    }

    public bool Validate(out string? error)
    {
        error = null;
        foreach (var row in _rows)
        {
            if (!row.Control.Validate(out error))
            {
                error = $"{row.Port.Label}: {error}";
                return false;
            }
        }

        return true;
    }

    private sealed class BindableRow
    {
        public FlowInputPortDef Port { get; init; } = null!;
        public FlowBindableInputControl Control { get; init; } = null!;
    }
}
