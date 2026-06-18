using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class LoginWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public bool Accepted { get; private set; }

    [RelayCommand]
    private void Accept()
    {
        ErrorMessage = string.Empty;
        Accepted = true;
    }

    [RelayCommand]
    private void Cancel()
    {
        ErrorMessage = string.Empty;
        Accepted = false;
    }
}
