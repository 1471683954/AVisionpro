using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.Core.Models;

namespace AVisionPro.App.Views;

public partial class VisionServerEditWindow : Window
{
    private readonly VisionServerEntry _source;

    public VisionServerEditWindow(VisionServerEntry entry)
    {
        InitializeComponent();
        _source = entry;
        Title = string.IsNullOrEmpty(entry.Id) ? "添加视觉服务器" : "编辑视觉服务器";
        TitleText.Text = Title;
        NameBox.Text = entry.Name;
        HostBox.Text = entry.Host;
        PortBox.Value = entry.Port > 0 ? entry.Port : 8888;
        AutoReconnectBox.IsChecked = entry.AutoReconnect;
    }

    public VisionServerEntry? Result { get; private set; }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowValidation("请输入服务器名称");
            return;
        }

        if (string.IsNullOrWhiteSpace(HostBox.Text))
        {
            ShowValidation("请输入服务器地址");
            return;
        }

        Result = new VisionServerEntry
        {
            Id = string.IsNullOrEmpty(_source.Id) ? Guid.NewGuid().ToString("N") : _source.Id,
            Name = NameBox.Text.Trim(),
            Host = HostBox.Text.Trim(),
            Port = (ushort)(PortBox.Value ?? 8888),
            AutoReconnect = AutoReconnectBox.IsChecked == true,
            ConnectionEnabled = _source.ConnectionEnabled,
        };
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void ShowValidation(string message)
    {
        TitleText.Text = message;
    }
}
