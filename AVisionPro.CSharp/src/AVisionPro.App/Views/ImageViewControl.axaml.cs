using Avalonia.Controls;
using AVisionPro.App.ViewModels;

namespace AVisionPro.App.Views;

public partial class ImageViewControl : UserControl
{
    public ImageViewControl()
    {
        InitializeComponent();
        Viewport.PixelProbeChanged += OnPixelProbeChanged;
        DataContextChanged += (_, _) => ClearPixelProbe();
    }

    private void OnPixelProbeChanged(object? sender, PixelProbeEventArgs e)
    {
        if (DataContext is not ImageSlotViewModel slot)
            return;

        slot.SetPixelProbe(
            e.HasValue ? e.X : null,
            e.HasValue ? e.Y : null,
            e.HasValue ? e.Gray : null);
    }

    private void ClearPixelProbe()
    {
        if (DataContext is ImageSlotViewModel slot)
            slot.SetPixelProbe(null, null, null);
    }
}
