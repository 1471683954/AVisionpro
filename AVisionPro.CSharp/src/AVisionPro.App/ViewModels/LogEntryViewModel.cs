using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AVisionPro.App.ViewModels;

public partial class LogEntryViewModel : ObservableObject
{
    public LogEntryViewModel(string timestamp, string type, string message)
    {
        Timestamp = timestamp;
        Type = type;
        Message = message;
    }

    public string Timestamp { get; }
    public string Type { get; }
    public string Message { get; }
    public string Display => $"[{Timestamp}] [{Type}] {Message}";

    public string Color => Type switch
    {
        "ERROR" => "#ff6b6b",
        "SUCCESS" => "#4ade80",
        "WARNING" => "#fbbf24",
        "COMMAND" => "#60a5fa",
        _ => "#e8edf4",
    };

    public IBrush ForegroundBrush => new SolidColorBrush(global::Avalonia.Media.Color.Parse(Color));
}
