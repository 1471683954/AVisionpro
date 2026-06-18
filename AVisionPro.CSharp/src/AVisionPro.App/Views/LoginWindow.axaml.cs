using Avalonia.Controls;
using Avalonia.Interactivity;
using AVisionPro.App.ViewModels;

namespace AVisionPro.App.Views;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        ViewModel = new LoginWindowViewModel();
        DataContext = ViewModel;
    }

    public LoginWindowViewModel ViewModel { get; }

    private void OnLoginClick(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
