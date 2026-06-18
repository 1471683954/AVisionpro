using Avalonia.Media;

namespace AVisionPro.App.FlowEditor;

/// <summary>
/// 与 FlowNodeSettingsWindow / 流程编辑器一致的脚本编辑器配色。
/// </summary>
internal static class ScriptEditorTheme
{
    public const string EditorBackground = "#101820";
    public const string SurfaceBackground = "#1a2430";
    public const string Border = "#3d5166";
    public const string TextPrimary = "#e8eef4";
    public const string TextSecondary = "#b8c9d9";
    public const string TextMuted = "#8a9aaa";
    public const string LineNumbers = "#6a7a88";
    public const string Accent = "#9ec8e8";
    public const string AccentStrong = "#6a9fd8";
    public const string Error = "#f87171";
    public const string SelectionBackground = "#2d4a62";

    public const string SyntaxKeyword = "#79C0FF";
    public const string SyntaxControlKeyword = "#C586C0";
    public const string SyntaxType = "#4EC9B0";
    public const string SyntaxString = "#CE9178";
    public const string SyntaxComment = "#7CB87A";
    public const string SyntaxNumber = "#B5CEA8";
    public const string SyntaxMethod = "#FFD866";
    public const string SyntaxPreprocessor = "#A0AEC0";
    public const string SyntaxDefault = "#E8EEF4";

    public const double EditorFontSize = 15;
    public static FontWeight EditorFontWeight => FontWeight.Bold;

    /// <summary>脚本面板左侧输入/输出表格字体与行高。</summary>
    public const double PanelFontSize = 12;
    public const double PanelRowMinHeight = 32;
    public const double PanelHeaderMinHeight = 28;

    public static IBrush EditorBackgroundBrush { get; } = Brush.Parse(EditorBackground);
    public static IBrush SurfaceBackgroundBrush { get; } = Brush.Parse(SurfaceBackground);
    public static IBrush BorderBrush { get; } = Brush.Parse(Border);
    public static IBrush TextPrimaryBrush { get; } = Brush.Parse(TextPrimary);
    public static IBrush TextSecondaryBrush { get; } = Brush.Parse(TextSecondary);
    public static IBrush TextMutedBrush { get; } = Brush.Parse(TextMuted);
    public static IBrush LineNumbersBrush { get; } = Brush.Parse(LineNumbers);
    public static IBrush AccentBrush { get; } = Brush.Parse(Accent);
    public static IBrush AccentStrongBrush { get; } = Brush.Parse(AccentStrong);
    public static IBrush ErrorBrush { get; } = Brush.Parse(Error);
}
