using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;

namespace AVisionPro.App.Views;

public partial class PlcFlowTriggerWindow : Window
{
    public PlcFlowTriggerWindow(
        IReadOnlyList<PlcVariableEntry> variables,
        IReadOnlyList<PlcFlowTriggerEntry> triggers,
        bool readOnly)
    {
        InitializeComponent();
        ViewModel = new PlcFlowTriggerDialogViewModel(variables, triggers, FlowStore.LoadFlows(), readOnly);
        DataContext = ViewModel;
    }

    public PlcFlowTriggerDialogViewModel ViewModel { get; }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.Accept();
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new PlcFlowTriggerEditWindow(PlcFlowTriggerEntry.CreateNew(), ViewModel.Variables, FlowStore.LoadFlows());
        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.AddTrigger(dialog.Result);
    }

    private async void OnEditClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedRow == null)
        {
            await ShowMessageAsync("提示", "请先选择要编辑的触发规则");
            return;
        }

        var source = ViewModel.SelectedRow.Entry;
        var dialog = new PlcFlowTriggerEditWindow(new PlcFlowTriggerEntry
        {
            Id = source.Id,
            VariableId = source.VariableId,
            FromValue = source.FromValue,
            ToValue = source.ToValue,
            FlowId = source.FlowId,
            Enabled = source.Enabled,
        }, ViewModel.Variables, FlowStore.LoadFlows());

        if (await dialog.ShowDialog<bool?>(this) != true || dialog.Result == null)
            return;

        ViewModel.UpdateTrigger(dialog.Result);
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        var error = ViewModel.RemoveSelectedTrigger();
        if (error != null)
            await ShowMessageAsync("提示", error);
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
