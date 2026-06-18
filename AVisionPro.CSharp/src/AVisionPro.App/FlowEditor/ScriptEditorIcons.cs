using Avalonia.Media;

namespace AVisionPro.App.FlowEditor;

internal static class ScriptEditorIcons
{
    /// <summary>格式化：多行对齐。</summary>
    public static StreamGeometry Format { get; } = Parse(
        "M3,4.5 H13 M3,7.5 H11 M3,10.5 H13 M3,13.5 H9");

    /// <summary>注释：双竖线。</summary>
    public static StreamGeometry Comment { get; } = Parse(
        "M4.5,3.5 V12.5 M7.5,3.5 V12.5");

    /// <summary>取消注释：双竖线 + 删除线。</summary>
    public static StreamGeometry Uncomment { get; } = Parse(
        "M4.5,3.5 V12.5 M7.5,3.5 V12.5 M3,8 H9");

    private static StreamGeometry Parse(string path) => StreamGeometry.Parse(path);
}
