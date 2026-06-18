using Avalonia.Media;

namespace AVisionPro.App.ViewModels;

public static class StatusBarColors
{
    public static readonly IBrush Normal = Brush("#5dd39e");
    public static readonly IBrush Error = Brush("#e07070");
    public static readonly IBrush Warning = Brush("#f0c060");
    public static readonly IBrush Neutral = Brush("#c8d4e0");

    public static IBrush ConnectionSummary(int connectedCount) =>
        connectedCount > 0 ? Normal : Error;

    public static IBrush PlcConnection(bool connected, bool connecting, string statusText)
    {
        if (connected)
            return Normal;
        if (connecting || statusText is "正在连接..." or "连接中...")
            return Warning;
        return Error;
    }

    public static IBrush FromMessage(string message)
    {
        if (message.Contains("失败", StringComparison.Ordinal)
            || message.Contains("错误", StringComparison.Ordinal))
            return Error;

        if (message.Contains("完成", StringComparison.Ordinal)
            || message.Contains("成功", StringComparison.Ordinal)
            || message.Contains("已保存", StringComparison.Ordinal)
            || message.Contains("已加载", StringComparison.Ordinal)
            || message is "就绪" or "登录成功")
            return Normal;

        if (message.Contains("运行中", StringComparison.Ordinal)
            || message.Contains("连接中", StringComparison.Ordinal))
            return Warning;

        return Neutral;
    }

    private static SolidColorBrush Brush(string hex) => new(Color.Parse(hex));
}
