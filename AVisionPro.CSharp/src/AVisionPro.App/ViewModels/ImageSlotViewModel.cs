using Avalonia.Media;
using Avalonia.Media.Imaging;
using AVisionPro.App.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AVisionPro.App.ViewModels;

public partial class ImageSlotViewModel : ViewModelBase
{
    public ImageSlotViewModel(int index) => Index = index;

    public int Index { get; }

    [ObservableProperty]
    private Bitmap? _image;

    [ObservableProperty]
    private ImageResultState _resultState = ImageResultState.None;

    public bool HasResult => ResultState != ImageResultState.None;
    public bool ShowPlaceholder => Image == null;
    public string ResultLabel => ResultState.Label();

    public IBrush ResultBackground => ResultState switch
    {
        ImageResultState.Ok => new SolidColorBrush(Color.Parse("#2ecc71")),
        ImageResultState.Ng => new SolidColorBrush(Color.Parse("#e74c3c")),
        _ => Brushes.Transparent,
    };

    [ObservableProperty]
    private string _pixelInfoText = "X: --  Y: --  灰度: --";

    public void SetPixelProbe(int? x, int? y, int? gray)
    {
        PixelInfoText = x is int px && y is int py && gray is int value
            ? $"X: {px}  Y: {py}  灰度: {value}"
            : "X: --  Y: --  灰度: --";
    }

    partial void OnImageChanged(Bitmap? value)
    {
        OnPropertyChanged(nameof(ShowPlaceholder));
        SetPixelProbe(null, null, null);
    }

    partial void OnResultStateChanged(ImageResultState value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(ResultLabel));
        OnPropertyChanged(nameof(ResultBackground));
    }
}
