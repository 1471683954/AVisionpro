using AVisionPro.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class SystemSettingsViewModel : ViewModelBase
{
    private readonly AppSettings _settings;

    public SystemSettingsViewModel(AppSettings settings, bool readOnly)
    {
        _settings = settings;
        ReadOnly = readOnly;
        LayoutRows = settings.LayoutRows;
        LayoutCols = settings.LayoutCols;
    }

    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;

    [ObservableProperty] private int _layoutRows = 1;
    [ObservableProperty] private int _layoutCols = 1;

    public string LayoutPreview => LayoutGridHelper.DisplayName(LayoutRows, LayoutCols);
    public bool Accepted { get; private set; }

    partial void OnLayoutRowsChanged(int value) => OnPropertyChanged(nameof(LayoutPreview));
    partial void OnLayoutColsChanged(int value) => OnPropertyChanged(nameof(LayoutPreview));

    [RelayCommand]
    private void Save()
    {
        if (ReadOnly)
        {
            Accepted = false;
            return;
        }

        _settings.SetLayoutGrid(LayoutRows, LayoutCols);
        _settings.SaveLayout();
        Accepted = true;
    }

    [RelayCommand]
    private void Cancel() => Accepted = false;
}
