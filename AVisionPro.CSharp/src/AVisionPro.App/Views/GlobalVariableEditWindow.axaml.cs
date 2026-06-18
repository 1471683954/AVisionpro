using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.Core.Models;

namespace AVisionPro.App.Views;

public partial class GlobalVariableEditWindow : Window
{
    private readonly GlobalVariableEntry _source;
    private readonly (string Label, GlobalVariableType Type)[] _types =
    [
        ("Bool", GlobalVariableType.Bool),
        ("Int", GlobalVariableType.Int),
        ("Float", GlobalVariableType.Float),
        ("String", GlobalVariableType.String),
    ];

    public GlobalVariableEditWindow(GlobalVariableEntry entry)
    {
        InitializeComponent();
        _source = entry;
        Title = string.IsNullOrEmpty(entry.Id) ? "添加全局变量" : "编辑全局变量";
        TitleText.Text = Title;
        NameBox.Text = entry.Name;
        TypeBox.ItemsSource = _types.Select(t => t.Label).ToArray();
        TypeBox.SelectedIndex = Math.Max(0, Array.FindIndex(_types, t => t.Type == entry.DataType));
        ValueBox.Text = entry.Value;
        DescriptionBox.Text = entry.Description;
        TypeBox.SelectionChanged += (_, _) =>
        {
            if (TypeBox.SelectedIndex >= 0)
                ValueBox.Watermark = GlobalVariableEntry.DefaultValueForType(_types[TypeBox.SelectedIndex].Type);
        };
        ValueBox.Watermark = GlobalVariableEntry.DefaultValueForType(entry.DataType);
    }

    public GlobalVariableEntry? Result { get; private set; }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            TitleText.Text = "请输入变量名";
            return;
        }

        var type = TypeBox.SelectedIndex >= 0 ? _types[TypeBox.SelectedIndex].Type : GlobalVariableType.Bool;
        if (!GlobalVariableValidation.Validate(type, ValueBox.Text ?? string.Empty, out var errorMessage))
        {
            TitleText.Text = errorMessage ?? "值无效";
            return;
        }

        Result = new GlobalVariableEntry
        {
            Id = string.IsNullOrEmpty(_source.Id) ? Guid.NewGuid().ToString("N") : _source.Id,
            GroupId = _source.GroupId,
            Name = NameBox.Text.Trim(),
            DataType = type,
            Value = GlobalVariableValidation.Normalize(type, ValueBox.Text ?? string.Empty),
            Description = DescriptionBox.Text?.Trim() ?? string.Empty,
        };
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
