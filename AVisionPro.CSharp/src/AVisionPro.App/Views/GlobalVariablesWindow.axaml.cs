using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.App.Views;

public partial class GlobalVariablesWindow : Window
{
    public GlobalVariablesWindow(bool editable)
    {
        InitializeComponent();
        ViewModel = new GlobalVariablesViewModel(AppSettings.Instance, !editable);
        DataContext = ViewModel;
    }

    public GlobalVariablesViewModel ViewModel { get; }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.SaveCommand.Execute(null);
        Close(ViewModel.Accepted);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private async void OnAddGroupClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new TextPromptWindow("添加分组", "分组名称", "新分组");
        var name = await dialog.ShowDialog<string?>(this);
        if (name == null)
            return;

        var error = ViewModel.AddGroup(name);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnRenameGroupClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedGroup == null)
        {
            await ShowMessageAsync("提示", "请先选择分组");
            return;
        }

        var dialog = new TextPromptWindow("重命名分组", "分组名称", ViewModel.SelectedGroup.Name);
        var name = await dialog.ShowDialog<string?>(this);
        if (name == null)
            return;

        var error = ViewModel.RenameGroup(name);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnRemoveGroupClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedGroup == null)
        {
            await ShowMessageAsync("提示", "请先选择分组");
            return;
        }

        var groupName = ViewModel.SelectedGroup.Name;
        var error = ViewModel.ValidateRemoveSelectedGroup();
        if (error != null)
        {
            await ShowMessageAsync(error.Contains("保留") || error.Contains("仍有") ? "无法删除" : "提示", error);
            return;
        }

        if (await ConfirmAsync($"确定删除分组「{groupName}」吗？") != true)
            return;

        ViewModel.RemoveSelectedGroup();
    }

    private async void OnAddVariableClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedGroup == null)
        {
            await ShowMessageAsync("提示", "请先选择分组");
            return;
        }

        var draft = GlobalVariableEntry.CreateNew(ViewModel.SelectedGroup.Id);
        var dialog = new GlobalVariableEditWindow(draft);
        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        var error = ViewModel.AddVariable(dialog.Result);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnEditVariableClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedVariable == null)
        {
            await ShowMessageAsync("提示", "请先选择变量");
            return;
        }

        var source = ViewModel.SelectedVariable;
        var dialog = new GlobalVariableEditWindow(new GlobalVariableEntry
        {
            Id = source.Id,
            GroupId = source.GroupId,
            Name = source.Name,
            DataType = source.DataType,
            Value = source.Value,
            Description = source.Description,
        });

        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        var error = ViewModel.UpdateVariable(dialog.Result);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnRemoveVariableClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedVariable == null)
        {
            await ShowMessageAsync("提示", "请先选择变量");
            return;
        }

        var name = ViewModel.SelectedVariable.Name;
        if (await ConfirmAsync($"确定删除变量「{name}」吗？") != true)
            return;

        var error = ViewModel.RemoveSelectedVariable();
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnApplyValueClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.ApplyWriteValue();
        if (error != null)
            await ShowMessageAsync("参数错误", error);
    }

    private async void OnMoveVariableUpClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.MoveSelectedVariable(-1);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async void OnMoveVariableDownClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.MoveSelectedVariable(1);
        if (error != null)
            await ShowMessageAsync("提示", error);
    }

    private async Task<bool?> ConfirmAsync(string message)
    {
        var dialog = new Window
        {
            Title = "确认",
            Width = 380,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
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

        if (dialog.Content is StackPanel panel
            && panel.Children[^1] is StackPanel buttons
            && buttons.Children[0] is Button ok
            && buttons.Children[1] is Button cancel)
        {
            ok.Click += (_, _) => dialog.Close(true);
            cancel.Click += (_, _) => dialog.Close(false);
        }

        return await dialog.ShowDialog<bool?>(this);
    }

    private async Task ShowMessageAsync(string title, string message)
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
