using System.Collections.ObjectModel;
using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AVisionPro.App.ViewModels;

public partial class GlobalVariablesViewModel : ViewModelBase
{
    private readonly AppSettings _settings;

    public GlobalVariablesViewModel(AppSettings settings, bool readOnly)
    {
        _settings = settings;
        ReadOnly = readOnly;

        foreach (var group in settings.GlobalVariableGroups)
            Groups.Add(CloneGroup(group));
        if (Groups.Count == 0)
            Groups.Add(GlobalVariableGroup.CreateDefault());

        foreach (var variable in settings.GlobalVariables)
            Variables.Add(CloneVariable(variable));

        SelectedGroup = Groups[0];
        RefreshFilteredVariables();
    }

    public bool ReadOnly { get; }
    public bool CanEdit => !ReadOnly;

    public ObservableCollection<GlobalVariableGroup> Groups { get; } = [];
    public ObservableCollection<GlobalVariableEntry> Variables { get; } = [];
    public ObservableCollection<GlobalVariableEntry> FilteredVariables { get; } = [];

    [ObservableProperty]
    private GlobalVariableGroup? _selectedGroup;

    [ObservableProperty]
    private GlobalVariableEntry? _selectedVariable;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _writeValue = string.Empty;

    public bool Accepted { get; private set; }

    partial void OnSelectedGroupChanged(GlobalVariableGroup? value)
    {
        RefreshFilteredVariables();
        SelectedVariable = null;
    }

    partial void OnSearchTextChanged(string value) => RefreshFilteredVariables();

    partial void OnSelectedVariableChanged(GlobalVariableEntry? value) =>
        WriteValue = value?.Value ?? string.Empty;

    public void RefreshFilteredVariables()
    {
        FilteredVariables.Clear();
        if (SelectedGroup == null)
            return;

        var keyword = SearchText.Trim();
        foreach (var entry in Variables)
        {
            if (entry.GroupId != SelectedGroup.Id)
                continue;
            if (!string.IsNullOrEmpty(keyword)
                && !entry.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                continue;

            FilteredVariables.Add(entry);
        }

        if (SelectedVariable != null && !FilteredVariables.Contains(SelectedVariable))
            SelectedVariable = null;
    }

    public string? AddGroup(string name)
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        var trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return "请输入分组名称";

        if (Groups.Any(g => g.Name == trimmed))
            return "分组名称已存在";

        var group = GlobalVariableGroup.CreateNew(trimmed);
        Groups.Add(group);
        SelectedGroup = group;
        return null;
    }

    public string? RenameGroup(string name)
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (SelectedGroup == null)
            return "请先选择分组";

        var trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return "请输入分组名称";

        if (Groups.Any(g => !ReferenceEquals(g, SelectedGroup) && g.Name == trimmed))
            return "分组名称已存在";

        SelectedGroup.Name = trimmed;
        OnPropertyChanged(nameof(Groups));
        return null;
    }

    public string? ValidateRemoveSelectedGroup()
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (SelectedGroup == null)
            return "请先选择分组";

        if (Groups.Count <= 1)
            return "至少保留一个分组";

        var groupId = SelectedGroup.Id;
        var varCount = Variables.Count(v => v.GroupId == groupId);
        if (varCount > 0)
            return $"分组「{SelectedGroup.Name}」下仍有 {varCount} 个变量，请先删除或移动后再删分组";

        return null;
    }

    public void RemoveSelectedGroup()
    {
        if (SelectedGroup == null)
            return;

        var index = Groups.IndexOf(SelectedGroup);
        Groups.Remove(SelectedGroup);
        SelectedGroup = Groups[Math.Min(index, Groups.Count - 1)];
    }

    public string? AddVariable(GlobalVariableEntry entry)
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (Variables.Any(v => v.GroupId == entry.GroupId && v.Name == entry.Name))
            return "该分组下变量名已存在";

        Variables.Add(entry);
        RefreshFilteredVariables();
        SelectedVariable = entry;
        return null;
    }

    public string? UpdateVariable(GlobalVariableEntry entry)
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        var index = -1;
        for (var i = 0; i < Variables.Count; i++)
        {
            if (Variables[i].Id == entry.Id)
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return "变量不存在";

        if (Variables.Any(v => v.Id != entry.Id && v.GroupId == entry.GroupId && v.Name == entry.Name))
            return "该分组下变量名已存在";

        Variables[index] = entry;
        RefreshFilteredVariables();
        SelectedVariable = entry;
        return null;
    }

    public string? RemoveSelectedVariable()
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (SelectedVariable == null)
            return "请先选择变量";

        Variables.Remove(SelectedVariable);
        SelectedVariable = null;
        RefreshFilteredVariables();
        return null;
    }

    public string? ApplyWriteValue()
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (SelectedVariable == null)
            return "请先选择变量";

        if (!GlobalVariableValidation.Validate(SelectedVariable.DataType, WriteValue, out var errorMessage))
            return errorMessage;

        SelectedVariable.Value = GlobalVariableValidation.Normalize(SelectedVariable.DataType, WriteValue);
        OnPropertyChanged(nameof(FilteredVariables));
        return null;
    }

    public string? MoveSelectedVariable(int delta)
    {
        if (ReadOnly)
            return "当前账号无编辑权限";

        if (SelectedVariable == null)
            return "请先选择变量";

        if (SelectedGroup == null)
            return "请先选择分组";

        var groupIndices = new List<int>();
        for (var i = 0; i < Variables.Count; i++)
        {
            if (Variables[i].GroupId == SelectedGroup.Id)
                groupIndices.Add(i);
        }

        var positionInGroup = groupIndices.FindIndex(i => Variables[i].Id == SelectedVariable.Id);
        if (positionInGroup < 0)
            return "变量不存在";

        var targetPosition = positionInGroup + delta;
        if (targetPosition < 0 || targetPosition >= groupIndices.Count)
            return null;

        var sourceIndex = groupIndices[positionInGroup];
        var targetIndex = groupIndices[targetPosition];
        (Variables[sourceIndex], Variables[targetIndex]) = (Variables[targetIndex], Variables[sourceIndex]);

        RefreshFilteredVariables();
        return null;
    }

    [RelayCommand]
    private void Save()
    {
        if (ReadOnly)
        {
            Accepted = false;
            return;
        }

        _settings.SetGlobalVariableGroups(Groups);
        _settings.SetGlobalVariables(Variables);
        _settings.SaveGlobalVariables();
        Accepted = true;
    }

    [RelayCommand]
    private void Cancel() => Accepted = false;

    private static GlobalVariableGroup CloneGroup(GlobalVariableGroup group) => new()
    {
        Id = group.Id,
        Name = group.Name,
    };

    private static GlobalVariableEntry CloneVariable(GlobalVariableEntry entry) => new()
    {
        Id = entry.Id,
        GroupId = entry.GroupId,
        Name = entry.Name,
        DataType = entry.DataType,
        Value = entry.Value,
        Description = entry.Description,
    };
}
