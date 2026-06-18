using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;

namespace AVisionPro.App.Views;

public partial class ChangePasswordWindow : Window
{
    public ChangePasswordWindow()
    {
        InitializeComponent();
        ViewModel = new ChangePasswordWindowViewModel();
        DataContext = ViewModel;
    }

    public ChangePasswordWindowViewModel ViewModel { get; }

    private void OnOkClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
