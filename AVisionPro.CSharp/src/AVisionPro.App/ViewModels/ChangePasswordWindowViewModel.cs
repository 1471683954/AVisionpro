using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class ChangePasswordWindowViewModel : ViewModelBase
{
    [ObservableProperty]
    private string _oldPassword = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    public bool Accepted { get; private set; }

    [RelayCommand]
    private void Accept() => Accepted = true;

    [RelayCommand]
    private void Cancel() => Accepted = false;
}
