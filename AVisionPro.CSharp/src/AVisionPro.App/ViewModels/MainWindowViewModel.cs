using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Media;
using Avalonia.Threading;
using AVisionPro.App.Models;
using AVisionPro.Auth;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;
using AVisionPro.Flow;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly AppServices _services;
    private readonly AuthManager _auth;
    private readonly AppSettings _settings;
    private readonly FlowRunnerManager _flowRunner;
    private readonly PlcClient _plc;
    private readonly VisionClientManager _vision;
    private readonly SerialService _serial;

    public MainWindowViewModel(AppServices services)
    {
        _services = services;
        _auth = services.Auth;
        _settings = services.Settings;
        _flowRunner = services.FlowRunner;
        _plc = services.Plc;
        _vision = services.Vision;
        _serial = services.Serial;

        RebuildImageGrid(_settings.LayoutRows, _settings.LayoutCols);
        WireEvents();
        UpdateAuthUi();
        UpdatePermissionUi();
        UpdateVisionStatus(_vision.ConnectedCount, _vision.ServerCount);
        UpdateSerialStatus(_serial.ConnectedCount, _serial.PortCount);
        UpdatePlcStatus(_plc.IsConnected, _plc.ConnectedIp);

        Log("AVisionPro 视觉监控客户端已启动", "INFO");
        Log($"已以管理员身份登录（{_auth.CurrentUsername}）", "INFO");
        Log("视觉/PLC/串口连接请在对应设置中开启", "INFO");
    }

    public ObservableCollection<ImageSlotViewModel> ImageSlots { get; } = [];
    public ObservableCollection<LogEntryViewModel> LogEntries { get; } = [];

    [ObservableProperty] private int _gridRows = 1;
    [ObservableProperty] private int _gridCols = 1;
    [ObservableProperty] private string _statusMessage = "就绪";
    [ObservableProperty] private IBrush _statusMessageForeground = StatusBarColors.Normal;
    [ObservableProperty] private string _visionStatusText = "0/0 已连接";
    [ObservableProperty] private IBrush _visionStatusForeground = StatusBarColors.Error;
    [ObservableProperty] private string _plcStatusText = "未连接";
    [ObservableProperty] private IBrush _plcStatusForeground = StatusBarColors.Error;
    [ObservableProperty] private string _serialStatusText = "0/0 已连接";
    [ObservableProperty] private IBrush _serialStatusForeground = StatusBarColors.Error;
    [ObservableProperty] private string _userInfoText = "用户: 未登录";
    [ObservableProperty] private string _roleInfoText = "权限: -";
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private bool _canAccessPlcSettings;
    [ObservableProperty] private bool _canAccessSystemSettings;
    [ObservableProperty] private bool _canSaveFlowScheme;

    public bool ShowLoginMenu => !IsLoggedIn;
    public bool ShowLogoutMenu => IsLoggedIn;

    partial void OnIsLoggedInChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowLoginMenu));
        OnPropertyChanged(nameof(ShowLogoutMenu));
    }

    partial void OnCanAccessPlcSettingsChanged(bool value)
    {
        LoadFlowSchemeCommand.NotifyCanExecuteChanged();
        SaveFlowSchemeAsCommand.NotifyCanExecuteChanged();
    }

    partial void OnCanSaveFlowSchemeChanged(bool value) =>
        SaveFlowSchemeCommand.NotifyCanExecuteChanged();

    public event EventHandler? LoginRequested;
    public event EventHandler? ChangePasswordRequested;
    public event EventHandler<bool>? PlcSettingsRequested;
    public event EventHandler<bool>? SerialSettingsRequested;
    public event EventHandler<bool>? VisionSettingsRequested;
    public event EventHandler<bool>? SystemSettingsRequested;
    public event EventHandler<bool>? GlobalVariablesRequested;
    public event EventHandler<bool>? FlowEditorRequested;
    public event EventHandler? FlowSchemeLoadRequested;
    public event EventHandler? FlowSchemeSaveRequested;
    public event EventHandler? FlowSchemeSaveAsRequested;
    public event EventHandler<DialogMessageEventArgs>? InfoDialogRequested;

    [RelayCommand]
    private void Login() => LoginRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Logout()
    {
        var username = _auth.CurrentUsername;
        _vision.DisconnectAll();
        _auth.Logout();
        Log($"用户 {username} 已注销", "INFO");
        UpdateAuthUi();
        UpdatePermissionUi();
        StatusMessage = "已注销";
        StatusMessageForeground = StatusBarColors.Neutral;
    }

    [RelayCommand]
    private void ChangePassword() => ChangePasswordRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenVisionSettings()
    {
        if (!EnsurePlcAccess("视觉服务器设置"))
            return;

        VisionSettingsRequested?.Invoke(this, _auth.CanEditPlcSettings());
    }

    [RelayCommand]
    private void OpenPlcSettings()
    {
        if (!EnsurePlcAccess("PLC 通信设置"))
            return;

        PlcSettingsRequested?.Invoke(this, _auth.CanEditPlcSettings());
    }

    [RelayCommand]
    private void OpenSerialSettings()
    {
        if (!EnsurePlcAccess("串口通信设置"))
            return;

        SerialSettingsRequested?.Invoke(this, _auth.CanEditPlcSettings());
    }

    [RelayCommand]
    private void OpenFlowSettings()
    {
        if (!EnsurePlcAccess("流程设置"))
            return;

        FlowEditorRequested?.Invoke(this, _auth.CanEditPlcSettings());
    }

    [RelayCommand(CanExecute = nameof(CanAccessPlcSettings))]
    private void LoadFlowScheme() => FlowSchemeLoadRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(CanSaveFlowScheme))]
    private void SaveFlowScheme() => FlowSchemeSaveRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand(CanExecute = nameof(CanAccessPlcSettings))]
    private void SaveFlowSchemeAs() => FlowSchemeSaveAsRequested?.Invoke(this, EventArgs.Empty);

    public void SetFlowSchemeSaveEnabled(bool enabled) =>
        CanSaveFlowScheme = enabled;

    public void OnFlowSchemeSaved(string filePath) =>
        Log($"流程方案已保存：{System.IO.Path.GetFileName(filePath)}", "INFO");

    public void OnFlowSchemeLoaded(string filePath) =>
        Log($"已加载流程方案：{System.IO.Path.GetFileName(filePath)}", "INFO");

    [RelayCommand]
    private void OpenSystemSettings()
    {
        if (!_auth.CanAccessSystemSettings())
        {
            ShowInfo("权限不足", "系统设置需要管理员权限");
            return;
        }

        SystemSettingsRequested?.Invoke(this, _auth.CanEditSystemSettings());
    }

    [RelayCommand]
    private void OpenGlobalVariables()
    {
        if (!EnsurePlcAccess("全局变量管理"))
            return;

        GlobalVariablesRequested?.Invoke(this, _auth.CanEditPlcSettings());
    }

    [RelayCommand]
    private void ClearLog()
    {
        LogEntries.Clear();
        Log("日志已清空", "INFO");
    }

    public void OnLoginSucceeded()
    {
        Log($"用户 {_auth.CurrentUsername} 已登录，权限: {_auth.CurrentRole.DisplayName()}", "SUCCESS");
        UpdateAuthUi();
        UpdatePermissionUi();
        StatusMessage = "登录成功";
        StatusMessageForeground = StatusBarColors.Normal;
    }

    public void OnVisionSettingsSaved()
    {
        _settings.Load();
        _vision.SyncServers();
        UpdateVisionStatus(_vision.ConnectedCount, _vision.ServerCount);
        Log($"视觉服务器配置已保存，共 {_settings.VisionServers.Count} 个，已连接 {_vision.ConnectedCount} 个", "INFO");
    }

    public void OnPlcSettingsSaved()
    {
        _settings.Load();
        UpdatePlcStatus(_plc.IsConnected, _plc.ConnectedIp);
        Log("PLC 通信设置已保存", "INFO");
        if (_settings.PlcConnectionEnabled)
            ConnectPlc();
        else if (_plc.IsConnected)
            _plc.Disconnect();
    }

    public void OnSerialSettingsSaved()
    {
        _settings.Load();
        _serial.SyncPorts();
        UpdateSerialStatus(_serial.ConnectedCount, _serial.PortCount);
        Log("串口通信设置已保存", "INFO");
    }

    public void OnGlobalVariablesSaved() => Log("全局变量配置已保存", "INFO");

    public void OnSystemSettingsSaved()
    {
        _settings.Load();
        RebuildImageGrid(_settings.LayoutRows, _settings.LayoutCols);
        Log($"系统设置已保存，图像排列: {LayoutGridHelper.DisplayName(_settings.LayoutRows, _settings.LayoutCols)}", "INFO");
    }

    public void OnFlowEditorOpened() => Log("已打开流程设置", "INFO");

    private void WireEvents()
    {
        _auth.LoginStateChanged += (_, _) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdateAuthUi();
                UpdatePermissionUi();
            });
        };

        _auth.UserChanged += (_, _) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdateAuthUi();
                UpdatePermissionUi();
            });
        };

        _flowRunner.LogMessage += (_, e) => Dispatcher.UIThread.Post(() => Log(e.Message, e.Type));
        _flowRunner.DisplayImageAt += (_, e) => Dispatcher.UIThread.Post(() => DisplayImageAt(e));

        _plc.ConnectionChanged += (_, connected) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdatePlcStatus(connected, _plc.ConnectedIp);
                if (connected)
                    Log($"PLC 已连接 {_plc.ConnectedIp}，触发变量轮询已启动", "SUCCESS");
                else
                    Log("PLC 连接已关闭", "INFO");
            });
        };

        _plc.StatusChanged += (_, _) =>
            Dispatcher.UIThread.Post(() => UpdatePlcStatus(_plc.IsConnected, _plc.ConnectedIp));

        _vision.ConnectionsSummaryChanged += (_, e) =>
            Dispatcher.UIThread.Post(() => UpdateVisionStatus(e.ConnectedCount, e.TotalCount));

        _vision.ServerConnectionChanged += (_, e) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                var server = _settings.ServerById(e.ServerId);
                if (server == null)
                    return;

                Log(e.Connected
                        ? $"视觉服务器已连接: {server.DisplayText}"
                        : $"视觉服务器已断开: {server.DisplayText}",
                    e.Connected ? "SUCCESS" : "WARNING");
            });
        };

        _serial.ConnectionsSummaryChanged += (_, e) =>
            Dispatcher.UIThread.Post(() => UpdateSerialStatus(e.ConnectedCount, e.TotalCount));

        _serial.PortConnectionChanged += (_, e) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                var port = _settings.SerialPortById(e.PortId);
                if (port == null)
                    return;

                Log(e.Connected
                        ? $"串口已连接: {port.DisplayText}"
                        : $"串口已断开: {port.DisplayText}",
                    e.Connected ? "SUCCESS" : "WARNING");
            });
        };
    }

    private void RebuildImageGrid(int rows, int cols)
    {
        if (!LayoutGridHelper.IsValid(rows, cols))
        {
            rows = 1;
            cols = 1;
        }

        GridRows = rows;
        GridCols = cols;
        ImageSlots.Clear();
        var count = rows * cols;
        for (var i = 0; i < count; i++)
            ImageSlots.Add(new ImageSlotViewModel(i));
    }

    private void DisplayImageAt(DisplayImageEventArgs e)
    {
        if (e.WindowIndex < 0 || e.WindowIndex >= ImageSlots.Count)
        {
            Log($"显示失败: 窗口 {e.WindowIndex + 1} 不存在（当前共 {ImageSlots.Count} 个窗口）", "ERROR");
            return;
        }

        try
        {
            using var ms = new MemoryStream(e.Data);
            var bitmap = new Avalonia.Media.Imaging.Bitmap(ms);
            var slot = ImageSlots[e.WindowIndex];
            slot.Image = bitmap;
            slot.ResultState = e.ShowResult
                ? (e.IsOk ? ImageResultState.Ok : ImageResultState.Ng)
                : ImageResultState.None;

            if (e.ShowResult)
            {
                var name = string.IsNullOrEmpty(e.VarName) ? "图像" : e.VarName;
                Log($"窗口 {e.WindowIndex + 1} 显示 {name} · {(e.IsOk ? "OK" : "NG")}",
                    e.IsOk ? "SUCCESS" : "WARNING");
            }
        }
        catch (Exception ex)
        {
            Log($"图像解码失败: {e.VarName} ({ex.Message})", "ERROR");
        }
    }

    private void ConnectPlc()
    {
        if (string.IsNullOrWhiteSpace(_settings.PlcIp))
        {
            Log("PLC 未配置，请在设置中配置", "WARNING");
            return;
        }

        if (!_plc.Connect(out var error))
        {
            Log($"PLC 连接失败: {error}", "WARNING");
            UpdatePlcStatus(false, string.Empty);
        }
    }

    private void UpdateAuthUi()
    {
        IsLoggedIn = _auth.IsLoggedIn;
        if (_auth.IsLoggedIn)
        {
            UserInfoText = $"用户: {_auth.CurrentUsername}";
            RoleInfoText = $"权限: {_auth.CurrentRole.DisplayName()}";
        }
        else
        {
            UserInfoText = "用户: 未登录";
            RoleInfoText = "权限: -";
        }
    }

    private void UpdatePermissionUi()
    {
        CanAccessPlcSettings = _auth.CanAccessPlcSettings();
        CanAccessSystemSettings = _auth.CanAccessSystemSettings();
    }

    private void UpdateVisionStatus(int connected, int total)
    {
        VisionStatusText = $"{connected}/{total} 已连接";
        VisionStatusForeground = StatusBarColors.ConnectionSummary(connected);
    }

    private void UpdateSerialStatus(int connected, int total)
    {
        SerialStatusText = $"{connected}/{total} 已连接";
        SerialStatusForeground = StatusBarColors.ConnectionSummary(connected);
    }

    private void UpdatePlcStatus(bool connected, string ip)
    {
        PlcStatusText = connected ? $"已连接 {ip}" : _plc.ConnectionStatusText;
        PlcStatusForeground = StatusBarColors.PlcConnection(connected, _plc.IsConnecting, PlcStatusText);
    }

    private void Log(string message, string type)
    {
        var timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        LogEntries.Add(new LogEntryViewModel(timestamp, type, message));
        while (LogEntries.Count > 500)
            LogEntries.RemoveAt(0);
    }

    private bool EnsurePlcAccess(string featureName)
    {
        if (_auth.CanAccessPlcSettings())
            return true;

        ShowInfo("权限不足", $"{featureName}需要工程师或以上权限");
        return false;
    }

    private void ShowInfo(string title, string message) =>
        InfoDialogRequested?.Invoke(this, new DialogMessageEventArgs(title, message));
}

public sealed class DialogMessageEventArgs : EventArgs
{
    public DialogMessageEventArgs(string title, string message)
    {
        Title = title;
        Message = message;
    }

    public string Title { get; }
    public string Message { get; }
}
