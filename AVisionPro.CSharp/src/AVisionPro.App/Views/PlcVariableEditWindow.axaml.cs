using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.Core.Models;

namespace AVisionPro.App.Views;

public partial class PlcVariableEditWindow : Window
{
    private readonly PlcVariableEntry _source;
    private readonly Func<string, string?>? _validateName;
    private readonly (string Label, PlcDataType Type)[] _types =
    [
        ("Int16", PlcDataType.Int16),
        ("Int32", PlcDataType.Int32),
        ("Float", PlcDataType.Float),
        ("Bool", PlcDataType.Bool),
        ("String", PlcDataType.String),
    ];

    public PlcVariableEditWindow(
        PlcVariableEntry entry,
        int defaultDbNumber,
        Func<string, string?>? validateName = null)
    {
        InitializeComponent();
        _source = entry;
        _validateName = validateName;
        Title = string.IsNullOrEmpty(entry.Id) ? "添加 PLC 变量" : "编辑 PLC 变量";
        TitleText.Text = Title;
        NameBox.Text = entry.Name;
        DbBox.Value = entry.DbNumber > 0 ? entry.DbNumber : defaultDbNumber;
        OffsetBox.Value = entry.Offset;
        TypeBox.ItemsSource = _types.Select(t => t.Label).ToArray();
        TypeBox.SelectedIndex = Math.Max(0, Array.FindIndex(_types, t => t.Type == entry.DataType));
        ByteSizeBox.Value = entry.ByteSize > 0 ? entry.ByteSize : PlcVariableEntry.DefaultByteSizeForType(entry.DataType);
        TypeBox.SelectionChanged += (_, _) =>
        {
            if (TypeBox.SelectedIndex >= 0)
                ByteSizeBox.Value = PlcVariableEntry.DefaultByteSizeForType(_types[TypeBox.SelectedIndex].Type);
        };
    }

    public PlcVariableEntry? Result { get; private set; }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            TitleText.Text = "请输入变量名";
            return;
        }

        var trimmedName = NameBox.Text.Trim();
        var nameError = _validateName?.Invoke(trimmedName);
        if (nameError != null)
        {
            TitleText.Text = nameError;
            return;
        }

        var type = TypeBox.SelectedIndex >= 0 ? _types[TypeBox.SelectedIndex].Type : PlcDataType.Int16;
        Result = new PlcVariableEntry
        {
            Id = string.IsNullOrEmpty(_source.Id) ? Guid.NewGuid().ToString("N") : _source.Id,
            Name = trimmedName,
            DbNumber = (int)(DbBox.Value ?? 1),
            Offset = (int)(OffsetBox.Value ?? 0),
            ByteSize = (int)(ByteSizeBox.Value ?? PlcVariableEntry.DefaultByteSizeForType(type)),
            DataType = type,
        };
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
