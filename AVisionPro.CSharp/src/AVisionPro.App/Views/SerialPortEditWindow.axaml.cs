using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.Core.Models;
using System.IO.Ports;

namespace AVisionPro.App.Views;

public partial class SerialPortEditWindow : Window
{
    private static readonly (string Label, string Value)[] ParityItems =
    [
        ("无", "none"),
        ("偶", "even"),
        ("奇", "odd"),
        ("Space", "space"),
        ("Mark", "mark"),
    ];

    private static readonly (string Label, string Value)[] StopBitsItems =
    [
        ("1", "1"),
        ("1.5", "1.5"),
        ("2", "2"),
    ];

    private readonly SerialPortEntry _source;

    public SerialPortEditWindow(SerialPortEntry entry)
    {
        InitializeComponent();
        _source = entry;
        Title = string.IsNullOrEmpty(entry.Id) ? "添加串口" : "编辑串口";
        TitleText.Text = Title;
        NameBox.Text = entry.Name;

        InitSimpleCombo(BaudBox, ["9600", "19200", "38400", "57600", "115200"],
            entry.BaudRate > 0 ? entry.BaudRate.ToString() : "9600");
        InitSimpleCombo(DataBitsBox, ["5", "6", "7", "8"],
            entry.DataBits > 0 ? entry.DataBits.ToString() : "8");
        InitLabeledCombo(ParityBox, ParityItems, entry.Parity);
        InitLabeledCombo(StopBitsBox, StopBitsItems, entry.StopBits);
        RefreshPortList(entry.PortName);
    }

    public SerialPortEntry? Result { get; private set; }

    private void OnRefreshPortsClick(object? sender, RoutedEventArgs e) =>
        RefreshPortList(GetSelectedPortName());

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            TitleText.Text = "请输入串口名称";
            return;
        }

        var portName = GetSelectedPortName();
        if (string.IsNullOrWhiteSpace(portName))
        {
            TitleText.Text = "请选择有效串口";
            return;
        }

        Result = new SerialPortEntry
        {
            Id = string.IsNullOrEmpty(_source.Id) ? Guid.NewGuid().ToString("N") : _source.Id,
            Name = NameBox.Text.Trim(),
            PortName = portName,
            BaudRate = int.Parse(BaudBox.SelectedItem?.ToString() ?? "9600"),
            DataBits = int.Parse(DataBitsBox.SelectedItem?.ToString() ?? "8"),
            Parity = GetLabeledValue(ParityBox, ParityItems),
            StopBits = GetLabeledValue(StopBitsBox, StopBitsItems),
            FlowControl = _source.FlowControl,
            ConnectionEnabled = _source.ConnectionEnabled,
            CurrentAngle = _source.CurrentAngle,
        };
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private string? GetSelectedPortName()
    {
        var value = PortBox.SelectedItem?.ToString();
        return string.IsNullOrWhiteSpace(value) || value.StartsWith('(') ? null : value;
    }

    private void RefreshPortList(string? preferredPort)
    {
        var ports = SerialPort.GetPortNames();
        if (ports.Length == 0)
        {
            PortBox.ItemsSource = new[] { "（未检测到串口）" };
            PortBox.SelectedIndex = 0;
            return;
        }

        PortBox.ItemsSource = ports;
        var index = Array.IndexOf(ports, preferredPort);
        if (index < 0 && !string.IsNullOrEmpty(_source.PortName))
            index = Array.IndexOf(ports, _source.PortName);
        PortBox.SelectedIndex = index >= 0 ? index : 0;
    }

    private static void InitSimpleCombo(ComboBox combo, string[] items, string current)
    {
        combo.ItemsSource = items;
        var index = Array.IndexOf(items, current);
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    private static void InitLabeledCombo(ComboBox combo, (string Label, string Value)[] items, string currentValue)
    {
        combo.ItemsSource = items.Select(i => i.Label).ToArray();
        combo.Tag = items;
        var index = Array.FindIndex(items, i => i.Value == currentValue);
        combo.SelectedIndex = index >= 0 ? index : 0;
    }

    private static string GetLabeledValue(ComboBox combo, (string Label, string Value)[] items)
    {
        if (combo.SelectedIndex >= 0 && combo.SelectedIndex < items.Length)
            return items[combo.SelectedIndex].Value;
        return items[0].Value;
    }
}
