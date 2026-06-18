using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;

namespace AVisionPro.App.Views;

public partial class SerialSettingsWindow : Window
{
    public SerialSettingsWindow(bool editable, SerialService serial)
    {
        InitializeComponent();
        ViewModel = new SerialSettingsViewModel(AppSettings.Instance, serial, !editable);
        DataContext = ViewModel;

        if (!editable)
            Title = "串口通信设置（只读）";
    }

    public SerialSettingsViewModel ViewModel { get; }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.PortRows.Count == 0)
        {
            ShowMessage("保存失败", "至少保留一个串口");
            return;
        }

        ViewModel.SaveCommand.Execute(null);
        Close(ViewModel.Accepted);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.Cancel();
        Close(false);
    }

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var entry = new SerialPortEntry();
        var dialog = new SerialPortEditWindow(entry);
        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.AddPort(dialog.Result);
    }

    private async void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null)
        {
            ShowMessage("提示", "请先选择要编辑的串口");
            return;
        }

        var source = ViewModel.SelectedRow.Entry;
        var dialog = new SerialPortEditWindow(new SerialPortEntry
        {
            Id = source.Id,
            Name = source.Name,
            PortName = source.PortName,
            BaudRate = source.BaudRate,
            DataBits = source.DataBits,
            Parity = source.Parity,
            StopBits = source.StopBits,
            FlowControl = source.FlowControl,
            ConnectionEnabled = source.ConnectionEnabled,
            CurrentAngle = source.CurrentAngle,
        });

        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.UpdatePort(dialog.Result);
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null)
        {
            ShowMessage("提示", "请先选择要删除的串口");
            return;
        }

        var port = ViewModel.SelectedRow.Entry;
        var confirm = new Window
        {
            Title = "确认删除",
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = $"确定删除串口 \"{port.Name}\" 吗？", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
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

        if (confirm.Content is StackPanel panel
            && panel.Children[^1] is StackPanel buttons
            && buttons.Children[0] is Button ok
            && buttons.Children[1] is Button cancel)
        {
            ok.Click += (_, _) => confirm.Close(true);
            cancel.Click += (_, _) => confirm.Close(false);
        }

        if (await confirm.ShowDialog<bool?>(this) != true)
            return;

        var error = ViewModel.RemoveSelectedPort();
        if (error != null)
            ShowMessage(error.Contains("保留") ? "删除失败" : "提示", error);
    }

    private async void ShowMessage(string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new Button
                    {
                        Content = "确定",
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        MinWidth = 72,
                    },
                },
            },
        };

        if (dialog.Content is StackPanel panel && panel.Children[^1] is Button okButton)
            okButton.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(this);
    }
}
