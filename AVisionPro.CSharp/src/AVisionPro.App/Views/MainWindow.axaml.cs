using Avalonia.Controls;
using AVisionPro.App.ViewModels;
using AVisionPro.Auth;
using AVisionPro.Core.Settings;

namespace AVisionPro.App.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _viewModel;
    private FlowEditorWindow? _flowEditorWindow;
    private string? _schemeFilePath;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        _viewModel = DataContext as MainWindowViewModel;
        if (_viewModel == null)
            return;

        _viewModel.LoginRequested += OnLoginRequested;
        _viewModel.ChangePasswordRequested += OnChangePasswordRequested;
        _viewModel.PlcSettingsRequested += OnPlcSettingsRequested;
        _viewModel.SerialSettingsRequested += OnSerialSettingsRequested;
        _viewModel.VisionSettingsRequested += OnVisionSettingsRequested;
        _viewModel.SystemSettingsRequested += OnSystemSettingsRequested;
        _viewModel.GlobalVariablesRequested += OnGlobalVariablesRequested;
        _viewModel.FlowEditorRequested += OnFlowEditorRequested;
        _viewModel.FlowSchemeLoadRequested += OnFlowSchemeLoadRequested;
        _viewModel.FlowSchemeSaveRequested += OnFlowSchemeSaveRequested;
        _viewModel.FlowSchemeSaveAsRequested += OnFlowSchemeSaveAsRequested;
        _viewModel.InfoDialogRequested += OnInfoDialogRequested;
    }

    private async void OnLoginRequested(object? sender, EventArgs e)
    {
        if (_viewModel == null)
            return;

        var dialog = new LoginWindow();
        var result = await dialog.ShowDialog<bool?>(this);
        if (result != true)
            return;

        var vm = dialog.ViewModel;
        if (!AuthManager.Instance.Login(vm.Username, vm.Password, out var error))
        {
            await ShowInfoAsync("登录失败", error ?? "登录失败");
            return;
        }

        _viewModel.OnLoginSucceeded();
    }

    private async void OnChangePasswordRequested(object? sender, EventArgs e)
    {
        if (!AuthManager.Instance.IsLoggedIn)
        {
            await ShowInfoAsync("提示", "请先登录");
            return;
        }

        var dialog = new ChangePasswordWindow();
        var result = await dialog.ShowDialog<bool?>(this);
        if (result != true)
            return;

        var vm = dialog.ViewModel;
        if (vm.NewPassword != vm.ConfirmPassword)
        {
            await ShowInfoAsync("修改失败", "两次输入的新密码不一致");
            return;
        }

        if (!AuthManager.Instance.ChangePassword(vm.OldPassword, vm.NewPassword, out var error))
        {
            await ShowInfoAsync("修改失败", error ?? "修改失败");
            return;
        }

        await ShowInfoAsync("修改成功", "密码已更新");
    }

    private async void OnPlcSettingsRequested(object? sender, bool editable)
    {
        var dialog = new PlcSettingsWindow(editable, AppServices.Instance.Plc);
        if (await dialog.ShowDialog<bool?>(this) == true)
            _viewModel?.OnPlcSettingsSaved();
    }

    private async void OnSerialSettingsRequested(object? sender, bool editable)
    {
        var dialog = new SerialSettingsWindow(editable, AppServices.Instance.Serial);
        if (await dialog.ShowDialog<bool?>(this) == true)
            _viewModel?.OnSerialSettingsSaved();
    }

    private async void OnVisionSettingsRequested(object? sender, bool editable)
    {
        var dialog = new VisionSettingsWindow(editable, AppServices.Instance.Vision);
        if (await dialog.ShowDialog<bool?>(this) == true)
            _viewModel?.OnVisionSettingsSaved();
    }

    private async void OnSystemSettingsRequested(object? sender, bool editable)
    {
        var dialog = new SystemSettingsWindow(editable);
        if (await dialog.ShowDialog<bool?>(this) == true)
            _viewModel?.OnSystemSettingsSaved();
    }

    private async void OnGlobalVariablesRequested(object? sender, bool editable)
    {
        var dialog = new GlobalVariablesWindow(editable);
        if (await dialog.ShowDialog<bool?>(this) == true)
            _viewModel?.OnGlobalVariablesSaved();
    }

    private void OnFlowEditorRequested(object? sender, bool editable)
    {
        var window = EnsureFlowEditor(editable, show: true);
        window.Activate();
        _viewModel?.OnFlowEditorOpened();
    }

    private async void OnFlowSchemeLoadRequested(object? sender, EventArgs e)
    {
        if (_viewModel == null || !_viewModel.CanAccessPlcSettings)
            return;

        var result = await FlowSchemeFileDialog.PickOpenAsync(this);
        if (result == null)
            return;

        try
        {
            var flows = FlowSchemeFile.ParseJson(result.Content);
            if (flows.Count == 0)
            {
                await ShowInfoAsync("加载失败", "方案文件中没有有效流程，请确认文件格式正确。");
                return;
            }

            FlowSchemeFile.ApplyToStore(flows);
            _schemeFilePath = IsWritablePath(result.Path) ? result.Path : null;
            _viewModel.OnFlowSchemeLoaded(result.Path ?? "方案");

            if (_flowEditorWindow != null)
                _flowEditorWindow.ApplyLoadedScheme(result.Path, result.Content);

            UpdateSchemeSaveState();
        }
        catch (Exception ex)
        {
            await ShowInfoAsync("加载失败", ex.Message);
        }
    }

    private async void OnFlowSchemeSaveRequested(object? sender, EventArgs e) =>
        await SaveFlowSchemeAsync();

    private async void OnFlowSchemeSaveAsRequested(object? sender, EventArgs e) =>
        await SaveFlowSchemeAsAsync();

    private async Task SaveFlowSchemeAsync()
    {
        if (_viewModel == null || !_viewModel.CanAccessPlcSettings)
            return;

        if (!AuthManager.Instance.CanEditPlcSettings())
            return;

        if (string.IsNullOrEmpty(_schemeFilePath) || !IsWritablePath(_schemeFilePath))
        {
            await SaveFlowSchemeAsAsync();
            return;
        }

        var items = GetCurrentStoreItems();
        if (items.Count == 0)
        {
            await ShowInfoAsync("保存失败", "方案中没有流程，请先在流程设置中添加流程。");
            return;
        }

        try
        {
            FlowSchemeFile.Save(_schemeFilePath, items);
            _viewModel.OnFlowSchemeSaved(_schemeFilePath);

            if (_flowEditorWindow != null)
                _flowEditorWindow.ViewModel.ApplySchemeSaved(_schemeFilePath);
        }
        catch (Exception ex)
        {
            await ShowInfoAsync("保存失败", ex.Message);
        }
    }

    private async Task SaveFlowSchemeAsAsync()
    {
        if (_viewModel == null || !_viewModel.CanAccessPlcSettings)
            return;

        if (!AuthManager.Instance.CanEditPlcSettings())
            return;

        _flowEditorWindow?.ViewModel.CommitToRuntimeStore();

        var json = GetCurrentSchemeJson();
        if (string.IsNullOrEmpty(json))
        {
            await ShowInfoAsync("保存失败", "方案中没有流程。请通过「设置 → 流程设置」添加流程后再保存。");
            return;
        }

        var path = await FlowSchemeFileDialog.PickSaveAndWriteAsync(this, json, _schemeFilePath);
        if (string.IsNullOrEmpty(path))
            return;

        _schemeFilePath = path;
        _viewModel.OnFlowSchemeSaved(path);
        UpdateSchemeSaveState();

        if (_flowEditorWindow != null)
            _flowEditorWindow.ViewModel.ApplySchemeSaved(path);
    }

    private string? GetCurrentSchemeJson()
    {
        if (_flowEditorWindow != null)
            return _flowEditorWindow.ViewModel.BuildSchemeJson();

        return FlowSchemeFile.SerializeFromStore();
    }

    private IReadOnlyList<FlowStore.FlowStoreItem> GetCurrentStoreItems()
    {
        _flowEditorWindow?.ViewModel.CommitToRuntimeStore();
        return FlowSchemeFile.ReadStoreItems();
    }

    private FlowEditorWindow EnsureFlowEditor(bool editable, bool show)
    {
        if (_flowEditorWindow == null)
        {
            _flowEditorWindow = new FlowEditorWindow(editable, _schemeFilePath);
            _flowEditorWindow.Closed += (_, _) =>
            {
                if (_flowEditorWindow != null && !_flowEditorWindow.ViewModel.ReadOnly)
                    _flowEditorWindow.ViewModel.CommitToRuntimeStore();

                _flowEditorWindow = null;
                UpdateSchemeSaveState();
            };
            _flowEditorWindow.ViewModel.SchemeStateChanged += (_, _) =>
            {
                if (_flowEditorWindow != null)
                    UpdateSchemeSaveState();
            };
        }

        if (show)
            _flowEditorWindow.Show(this);

        return _flowEditorWindow;
    }

    private void UpdateSchemeSaveState()
    {
        var canEdit = AuthManager.Instance.CanEditPlcSettings();
        var canSave = canEdit
            && !string.IsNullOrEmpty(_schemeFilePath)
            && IsWritablePath(_schemeFilePath)
            && FlowSchemeFile.ReadStoreItems().Count > 0;

        _viewModel?.SetFlowSchemeSaveEnabled(canSave);
    }

    private static bool IsWritablePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && Path.IsPathRooted(path);

    private async void OnInfoDialogRequested(object? sender, DialogMessageEventArgs e) =>
        await ShowInfoAsync(e.Title, e.Message);

    private async Task ShowInfoAsync(string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 360,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new Button
                    {
                        Content = "确定",
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    },
                },
            },
        };

        if (dialog.Content is StackPanel panel && panel.Children[^1] is Button okButton)
            okButton.Click += (_, _) => dialog.Close();

        await dialog.ShowDialog(this);
    }
}
