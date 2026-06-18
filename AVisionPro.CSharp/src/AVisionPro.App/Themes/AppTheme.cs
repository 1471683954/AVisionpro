using Avalonia.Media;

namespace AVisionPro.App.Themes;

/// <summary>应用全局主题色，供 C# 控件绘制与 XAML DynamicResource 保持一致。</summary>
public static class AppTheme
{
    public const string Background = "#141c26";
    public const string Surface = "#171f28";
    public const string SurfaceElevated = "#1a2430";
    public const string InputBackground = "#121820";
    public const string Toolbar = "#1a2430";
    public const string Border = "#354656";
    public const string BorderSubtle = "#2a3848";
    public const string TextPrimary = "#f0f4f8";
    public const string TextSecondary = "#d0dae4";
    public const string TextMuted = "#8a9aaa";
    public const string Accent = "#2d6a9f";
    public const string AccentStrong = "#3d7ab8";
    public const string AccentHover = "#4a90c8";
    public const string Success = "#1e6b45";
    public const string Selection = "#2d4a62";
    public const string TableHeader = "#243444";
    public const string TableZebra = "#1e2834";
    public const string TableResizeThumb = "#354656";

    public static IBrush ToolbarBrush { get; } = Brush.Parse(Toolbar);
    public static IBrush BackgroundBrush { get; } = Brush.Parse(Background);
    public static IBrush SurfaceBrush { get; } = Brush.Parse(Surface);
    public static IBrush InputBackgroundBrush { get; } = Brush.Parse(InputBackground);
    public static IBrush BorderBrush { get; } = Brush.Parse(Border);
    public static IBrush BorderSubtleBrush { get; } = Brush.Parse(BorderSubtle);
    public static IBrush TextPrimaryBrush { get; } = Brush.Parse(TextPrimary);
    public static IBrush TextSecondaryBrush { get; } = Brush.Parse(TextSecondary);
    public static IBrush TextMutedBrush { get; } = Brush.Parse(TextMuted);
    public static IBrush AccentBrush { get; } = Brush.Parse(Accent);
    public static IBrush AccentHoverBrush { get; } = Brush.Parse(AccentHover);
    public static IBrush SelectionBrush { get; } = Brush.Parse(Selection);
}
