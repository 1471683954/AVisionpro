using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using AVisionPro.Scripting;

namespace AVisionPro.App.Views;

public partial class ScriptReferencesWindow : Window
{
    private readonly bool _readOnly;
    private readonly ObservableCollection<ScriptReferenceEntry> _builtInEntries = [];
    private readonly ObservableCollection<ScriptReferenceEntry> _userEntries = [];

    public ScriptReferencesWindow(IReadOnlyList<FlowScriptReferenceItem> references, bool readOnly)
    {
        InitializeComponent();
        _readOnly = readOnly;

        foreach (var item in FlowScriptBuiltInReferences.GetAll())
            _builtInEntries.Add(ScriptReferenceEntry.FromBuiltIn(item));

        foreach (var reference in references)
            _userEntries.Add(ScriptReferenceEntry.FromUser(reference));

        BuiltInGrid.ItemsSource = _builtInEntries;
        UserReferencesGrid.ItemsSource = _userEntries;
        UserReferencesGrid.SelectionChanged += (_, _) => RefreshButtons();
        RefreshButtons();
    }

    public static async Task<IReadOnlyList<FlowScriptReferenceItem>?> ShowAsync(
        Window owner,
        IReadOnlyList<FlowScriptReferenceItem> references,
        bool readOnly)
    {
        var dialog = new ScriptReferencesWindow(references, readOnly);
        var ok = await dialog.ShowDialog<bool?>(owner).ConfigureAwait(true);
        return ok == true ? dialog.ToResult() : null;
    }

    private void RefreshButtons()
    {
        var hasSelection = UserReferencesGrid.SelectedItem is ScriptReferenceEntry;
        AddButton.IsEnabled = !_readOnly;
        RemoveButton.IsEnabled = !_readOnly && hasSelection;
        OkButton.IsEnabled = true;
    }

    private async void OnAddClick(object? sender, RoutedEventArgs e)
    {
        if (_readOnly)
            return;

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择引用 DLL",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("程序集") { Patterns = ["*.dll"] },
            ],
        }).ConfigureAwait(true);

        if (files.Count == 0)
            return;

        foreach (var file in files)
        {
            var path = file.TryGetLocalPath() ?? file.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path))
                continue;

            if (_userEntries.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))
                || _builtInEntries.Any(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;

            _userEntries.Add(new ScriptReferenceEntry
            {
                Category = "附加",
                Name = Path.GetFileNameWithoutExtension(path),
                Path = path,
            });
        }

        RefreshButtons();
    }

    private void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (_readOnly || UserReferencesGrid.SelectedItem is not ScriptReferenceEntry selected || selected.IsBuiltIn)
            return;

        _userEntries.Remove(selected);
        RefreshButtons();
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;

        foreach (var entry in _builtInEntries)
        {
            if (!File.Exists(entry.Path))
            {
                ErrorText.Text = $"内置引用缺失: {entry.Name} ({entry.Path})";
                ErrorText.IsVisible = true;
                return;
            }
        }

        if (!_readOnly)
        {
            foreach (var entry in _userEntries)
            {
                if (string.IsNullOrWhiteSpace(entry.Path))
                {
                    ErrorText.Text = "存在空路径的附加引用，请移除或重新选择。";
                    ErrorText.IsVisible = true;
                    return;
                }

                if (!File.Exists(entry.Path))
                {
                    ErrorText.Text = $"引用 DLL 不存在: {entry.Path}";
                    ErrorText.IsVisible = true;
                    return;
                }
            }
        }

        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private IReadOnlyList<FlowScriptReferenceItem> ToResult() =>
        _userEntries
            .Where(entry => !entry.IsBuiltIn && !string.IsNullOrWhiteSpace(entry.Path))
            .Select(entry => new FlowScriptReferenceItem
            {
                Name = string.IsNullOrWhiteSpace(entry.Name)
                    ? Path.GetFileNameWithoutExtension(entry.Path)
                    : entry.Name.Trim(),
                Path = entry.Path.Trim(),
            })
            .ToList();
}
