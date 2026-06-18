using Avalonia.Media;
using AVisionPro.Core.Models;
using AVisionPro.Devices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class SerialPortRowViewModel : ViewModelBase
{
    private readonly SerialSettingsViewModel _owner;

    public SerialPortRowViewModel(SerialSettingsViewModel owner, SerialPortEntry entry)
    {
        _owner = owner;
        Entry = entry;
        RefreshStatus(owner.Serial);
    }

    public SerialPortEntry Entry { get; }

    public string Name => Entry.Name;
    public string PortName => Entry.PortName;
    public int BaudRate => Entry.BaudRate;
    public string ParamsText => $"{Entry.DataBits}/{Entry.Parity}/{Entry.StopBits}";

    [ObservableProperty] private string _statusText = "未连接";
    [ObservableProperty] private string _actionText = "连接";
    [ObservableProperty] private IBrush _statusForeground = new SolidColorBrush(Color.Parse("#9aa8b8"));

    public void RefreshStatus(SerialService serial)
    {
        StatusText = serial.ConnectionStatusText(Entry.Id);
        var connected = serial.IsConnected(Entry.Id);
        var connecting = serial.IsConnecting(Entry.Id);
        ActionText = connected ? "断开" : connecting ? "取消" : "连接";
        StatusForeground = StatusBrush(StatusText, connected);
    }

    [RelayCommand(CanExecute = nameof(CanToggleConnection))]
    private void ToggleConnection() => _owner.TogglePortConnection(Entry.Id);

    private bool CanToggleConnection() => _owner.CanEdit;

    private static IBrush StatusBrush(string statusText, bool connected)
    {
        if (connected || statusText == "已连接")
            return new SolidColorBrush(Color.Parse("#5dd39e"));
        if (statusText is "连接中..." or "正在连接...")
            return new SolidColorBrush(Color.Parse("#ffd060"));
        if (statusText.Contains("拒绝", StringComparison.Ordinal)
            || statusText.Contains("错误", StringComparison.Ordinal)
            || statusText.Contains("denied", StringComparison.OrdinalIgnoreCase))
        {
            return new SolidColorBrush(Color.Parse("#e07070"));
        }

        return new SolidColorBrush(Color.Parse("#9aa8b8"));
    }
}
