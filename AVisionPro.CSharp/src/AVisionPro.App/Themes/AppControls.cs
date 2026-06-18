using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AVisionPro.App.Themes;

/// <summary>与全局主题一致的控制栏、工具按钮工厂。</summary>
public static class AppControls
{
    public static Border CreateControlBar(Control child, Thickness? padding = null) => new()
    {
        Classes = { "app-controlbar" },
        Padding = padding ?? new Thickness(8, 6),
        Child = child,
    };

    public static Border CreateTableHeader(Control child) => new()
    {
        Classes = { "app-table-header" },
        Child = child,
    };

    public static StackPanel CreateActionBar(params Control[] children)
    {
        var panel = new StackPanel
        {
            Classes = { "app-actionbar" },
            Orientation = Orientation.Horizontal,
            Spacing = 8,
        };
        foreach (var child in children)
            panel.Children.Add(child);
        return panel;
    }

    public static Button CreateToolButton(string text, bool enabled = true, string styleClass = "ghost") =>
        CreateStyledButton(text, enabled, styleClass);

    public static Button CreatePrimaryButton(string text, bool enabled = true) =>
        CreateStyledButton(text, enabled, "primary");

    public static Button CreateSuccessButton(string text, bool enabled = true) =>
        CreateStyledButton(text, enabled, "success");

    public static TextBlock CreateMutedStatus(string text) => new()
    {
        Text = text,
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = AppTheme.TextMutedBrush,
        FontSize = 12,
        TextWrapping = TextWrapping.Wrap,
    };

    private static Button CreateStyledButton(string text, bool enabled, string styleClass)
    {
        var button = new Button
        {
            Content = text,
            MinHeight = 32,
            IsEnabled = enabled,
        };
        if (!string.IsNullOrWhiteSpace(styleClass))
            button.Classes.Add(styleClass);
        return button;
    }
}
