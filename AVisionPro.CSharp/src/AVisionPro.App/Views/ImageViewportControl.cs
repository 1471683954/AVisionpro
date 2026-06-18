using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using AVisionPro.App.Models;

namespace AVisionPro.App.Views;

/// <summary>单窗口图像视口：默认适应窗口，滚轮缩放、拖拽平移、双击复位。</summary>
public sealed class ImageViewportControl : Control
{
    private const double MinScale = 0.05;
    private const double MaxScale = 32.0;
    private const double ZoomStep = 1.15;

    public static readonly StyledProperty<Bitmap?> ImageProperty =
        AvaloniaProperty.Register<ImageViewportControl, Bitmap?>(nameof(Image));

    public static readonly StyledProperty<ImageResultState> ResultStateProperty =
        AvaloniaProperty.Register<ImageViewportControl, ImageResultState>(nameof(ResultState));

    private double _scale = 1.0;
    private Vector _offset;
    private bool _dragging;
    private Point _lastDragPos;
    private bool _userAdjusted;
    private BitmapPixelSampler? _pixelSampler;
    private int? _lastProbeX;
    private int? _lastProbeY;

    static ImageViewportControl()
    {
        FocusableProperty.OverrideDefaultValue<ImageViewportControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<ImageViewportControl>(true);
    }

    public ImageViewportControl()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        ImageProperty.Changed.AddClassHandler<ImageViewportControl>((control, _) => control.OnImageChanged());
        ResultStateProperty.Changed.AddClassHandler<ImageViewportControl>((control, _) => control.InvalidateVisual());
        DoubleTapped += OnDoubleTapped;
    }

    public Bitmap? Image
    {
        get => GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    public ImageResultState ResultState
    {
        get => GetValue(ResultStateProperty);
        set => SetValue(ResultStateProperty, value);
    }

    public event EventHandler<PixelProbeEventArgs>? PixelProbeChanged;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Image != null && !_userAdjusted)
            FitToWindow();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Image == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        _dragging = true;
        _lastDragPos = e.GetPosition(this);
        e.Pointer.Capture(this);
        Cursor = new Cursor(StandardCursorType.Hand);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            Cursor = Image != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            UpdatePixelProbe(e.GetPosition(this));
            return;
        }

        var pos = e.GetPosition(this);
        _offset += pos - _lastDragPos;
        _lastDragPos = pos;
        _userAdjusted = true;
        InvalidateVisual();
        UpdatePixelProbe(pos);
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ClearPixelProbe();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging || e.InitialPressMouseButton != MouseButton.Left)
            return;

        _dragging = false;
        if (e.Pointer.Captured == this)
            e.Pointer.Capture(null);
        Cursor = Image != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        e.Handled = true;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Image == null)
            return;

        var delta = e.Delta.Y;
        if (Math.Abs(delta) < double.Epsilon)
            return;

        var factor = delta > 0 ? ZoomStep : 1.0 / ZoomStep;
        ZoomAt(e.GetPosition(this), factor);
        _userAdjusted = true;
        e.Handled = true;
    }

    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Image == null)
            return;

        ResetView();
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        context.FillRectangle(GetBackgroundBrush(), bounds);

        var image = Image;
        if (image == null)
        {
            DrawPlaceholder(context, bounds);
            DrawResultChrome(context, bounds);
            return;
        }

        var srcW = image.Size.Width;
        var srcH = image.Size.Height;
        if (srcW <= 0 || srcH <= 0)
        {
            DrawPlaceholder(context, bounds);
            return;
        }

        var destRect = new Rect(_offset.X, _offset.Y, srcW * _scale, srcH * _scale);
        context.DrawImage(image, new Rect(0, 0, srcW, srcH), destRect);
        DrawResultChrome(context, bounds);
    }

    private void OnImageChanged()
    {
        _userAdjusted = false;
        _pixelSampler = BitmapPixelSampler.TryCreate(Image);
        _lastProbeX = null;
        _lastProbeY = null;
        if (Image == null)
        {
            _scale = 1.0;
            _offset = default;
            ClearPixelProbe();
        }
        else if (Bounds.Width > 0 && Bounds.Height > 0)
        {
            FitToWindow();
        }

        InvalidateVisual();
    }

    private void FitToWindow()
    {
        var image = Image;
        if (image == null || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var srcW = image.Size.Width;
        var srcH = image.Size.Height;
        if (srcW <= 0 || srcH <= 0)
            return;

        var sx = Bounds.Width / srcW;
        var sy = Bounds.Height / srcH;
        _scale = Math.Clamp(Math.Min(sx, sy), MinScale, MaxScale);

        var displayW = srcW * _scale;
        var displayH = srcH * _scale;
        _offset = new Vector((Bounds.Width - displayW) / 2.0, (Bounds.Height - displayH) / 2.0);
        InvalidateVisual();
    }

    private void ResetView()
    {
        _userAdjusted = false;
        FitToWindow();
    }

    private void ZoomAt(Point widgetPos, double factor)
    {
        var image = Image;
        if (image == null)
            return;

        var oldScale = _scale;
        var newScale = Math.Clamp(oldScale * factor, MinScale, MaxScale);
        if (Math.Abs(oldScale - newScale) < 1e-9)
            return;

        var imagePoint = ImagePointAt(widgetPos, oldScale);
        _scale = newScale;
        _offset = widgetPos - imagePoint * _scale;
        InvalidateVisual();
    }

    private Vector ImagePointAt(Point widgetPos, double scale)
    {
        if (Math.Abs(scale) < 1e-9)
            return default;
        return (widgetPos - new Point(_offset.X, _offset.Y)) / scale;
    }

    private void UpdatePixelProbe(Point widgetPos)
    {
        var sampler = _pixelSampler;
        if (sampler == null)
        {
            ClearPixelProbe();
            return;
        }

        var imagePoint = ImagePointAt(widgetPos, _scale);
        var x = (int)Math.Floor(imagePoint.X);
        var y = (int)Math.Floor(imagePoint.Y);
        if (!sampler.TryGetGray(x, y, out var gray))
        {
            ClearPixelProbe();
            return;
        }

        if (_lastProbeX == x && _lastProbeY == y)
            return;

        _lastProbeX = x;
        _lastProbeY = y;
        PixelProbeChanged?.Invoke(this, new PixelProbeEventArgs(x, y, gray));
    }

    private void ClearPixelProbe()
    {
        if (_lastProbeX == null && _lastProbeY == null)
            return;

        _lastProbeX = null;
        _lastProbeY = null;
        PixelProbeChanged?.Invoke(this, PixelProbeEventArgs.Empty);
    }

    private IBrush GetBackgroundBrush() => ResultState switch
    {
        ImageResultState.Ok => new SolidColorBrush(Color.Parse("#1a2e24")),
        ImageResultState.Ng => new SolidColorBrush(Color.Parse("#2e1a1a")),
        _ => new SolidColorBrush(Color.Parse("#141c26")),
    };

    private static void DrawPlaceholder(DrawingContext context, Rect bounds)
    {
        var text = new FormattedText(
            "暂无图像\n滚轮缩放 · 拖拽平移 · 双击适应窗口",
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default),
            13,
            new SolidColorBrush(Color.Parse("#8a9aaa")));
        context.DrawText(text, new Point(
            (bounds.Width - text.Width) / 2,
            (bounds.Height - text.Height) / 2));
    }

    private void DrawResultChrome(DrawingContext context, Rect bounds)
    {
        if (ResultState == ImageResultState.None)
            return;

        var borderColor = ResultState == ImageResultState.Ok
            ? Color.Parse("#2ecc71")
            : Color.Parse("#e74c3c");
        var pen = new Pen(new SolidColorBrush(borderColor), 4);
        context.DrawRectangle(null, pen, bounds.Deflate(2));
    }
}
