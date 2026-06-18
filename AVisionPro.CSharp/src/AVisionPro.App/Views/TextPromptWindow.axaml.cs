using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AVisionPro.App.Views;

public partial class TextPromptWindow : Window
{
    public TextPromptWindow(string title, string watermark, string initialText)
    {
        InitializeComponent();
        PromptTitle = title;
        Watermark = watermark;
        InitialText = initialText;
        DataContext = this;
        Opened += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
    }

    public string PromptTitle { get; }
    public string Watermark { get; }
    public string InitialText { get; }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        Close(InputBox.Text?.Trim());
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }
}
