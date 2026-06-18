using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;
using AVisionPro.Core.Settings;

namespace AVisionPro.App.Views;

public partial class SystemSettingsWindow : Window
{
    public SystemSettingsWindow(bool editable)
    {
        InitializeComponent();
        ViewModel = new SystemSettingsViewModel(AppSettings.Instance, !editable);
        DataContext = ViewModel;
    }

    public SystemSettingsViewModel ViewModel { get; }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ViewModel.SaveCommand.Execute(null);
        Close(ViewModel.Accepted);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
