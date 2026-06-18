using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;

namespace AVisionPro.App.Views;

public partial class VisionSettingsWindow : Window
{
    public VisionSettingsWindow(bool editable, VisionClientManager vision)
    {
        InitializeComponent();
        ViewModel = new VisionSettingsViewModel(AppSettings.Instance, vision, !editable);
        DataContext = ViewModel;

        if (!editable)
        {
            Title = "视觉服务器（只读）";
        }
    }

    public VisionSettingsViewModel ViewModel { get; }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.ServerRows.Count == 0)
        {
            ShowMessage("保存失败", "至少保留一个视觉服务器");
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
        var entry = new VisionServerEntry { AutoReconnect = true };
        var dialog = new VisionServerEditWindow(entry);
        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.AddServer(dialog.Result);
    }

    private async void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null)
        {
            ShowMessage("提示", "请先选择要编辑的服务器");
            return;
        }

        var source = ViewModel.SelectedRow.Entry;
        var dialog = new VisionServerEditWindow(new VisionServerEntry
        {
            Id = source.Id,
            Name = source.Name,
            Host = source.Host,
            Port = source.Port,
            AutoReconnect = source.AutoReconnect,
            ConnectionEnabled = source.ConnectionEnabled,
        });

        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.UpdateServer(dialog.Result);
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null)
        {
            ShowMessage("提示", "请先选择要删除的服务器");
            return;
        }

        var server = ViewModel.SelectedRow.Entry;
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
                    new TextBlock { Text = $"确定删除服务器 \"{server.Name}\" 吗？", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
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

        var error = ViewModel.RemoveSelectedServer();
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
