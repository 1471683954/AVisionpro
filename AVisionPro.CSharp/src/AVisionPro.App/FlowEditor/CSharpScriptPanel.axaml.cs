using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using AVisionPro.App.Controls;
using AVisionPro.App.Themes;
using AVisionPro.App.Views;
using AVisionPro.Core.Flow;
using AVisionPro.Flow;
using AVisionPro.Scripting;

namespace AVisionPro.App.FlowEditor;

public partial class CSharpScriptPanel : UserControl
{
    private bool _readOnly;
    private Window? _owner;
    private FlowGraphNode? _node;
    private FlowCanvasState? _state;
    private string _flowId = string.Empty;

    private ResizableTableColumns? _inputTableColumns;
    private ResizableTableColumns? _outputTableColumns;
    private StackPanel? _inputRowsHost;
    private StackPanel? _outputRowsHost;
    private CSharpScriptEditorControl? _editor;
    private TextBlock? _dllStatusBlock;
    private TextBlock? _compileErrorBlock;
    private Border? _compileErrorPanel;
    private TextBlock? _compileStatusBlock;
    private Button? _compileButton;
    private JsonObject? _configRef;

    public event Action? RunRequested;

    private readonly List<InputRowEditor> _inputRows = [];
    private readonly List<OutputRowEditor> _outputRows = [];
    private readonly List<FlowScriptReferenceItem> _references = [];

    public CSharpScriptPanel()
    {
        InitializeComponent();
    }

    public void Initialize(
        Window owner,
        FlowGraphNode node,
        FlowCanvasState state,
        string flowId,
        bool readOnly)
    {
        _readOnly = readOnly;
        _owner = owner;
        _node = node;
        _state = state;
        _flowId = flowId;

        _inputRows.Clear();
        _outputRows.Clear();
        _references.Clear();
        RootGrid.Children.Clear();

        var toolbarContent = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
        };
        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _compileButton = AppControls.CreateSuccessButton("▶ 编译", !readOnly);
        _compileButton.Click += (_, _) => CompileCurrentConfig();
        buttonRow.Children.Add(_compileButton);
        var runButton = AppControls.CreateSuccessButton("▶ 运行", !readOnly);
        runButton.Click += (_, _) => RunRequested?.Invoke();
        buttonRow.Children.Add(runButton);
        var exportButton = AppControls.CreateToolButton("导出工程");
        exportButton.Click += async (_, _) => await ExportProjectAsync().ConfigureAwait(true);
        buttonRow.Children.Add(exportButton);
        var referencesButton = AppControls.CreateToolButton("引用库");
        referencesButton.Click += async (_, _) => await OpenReferencesWindowAsync().ConfigureAwait(true);
        buttonRow.Children.Add(referencesButton);
        toolbarContent.Children.Add(buttonRow);
        _compileStatusBlock = AppControls.CreateMutedStatus(string.Empty);
        _compileStatusBlock.Margin = new Thickness(12, 0, 0, 0);
        Grid.SetColumn(_compileStatusBlock, 1);
        toolbarContent.Children.Add(_compileStatusBlock);
        _dllStatusBlock = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = AppTheme.TextSecondaryBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetColumn(_dllStatusBlock, 2);
        toolbarContent.Children.Add(_dllStatusBlock);

        var toolbar = AppControls.CreateControlBar(toolbarContent, new Thickness(8, 6));
        toolbar.Margin = new Thickness(0, 0, 0, 8);
        Grid.SetRow(toolbar, 0);
        RootGrid.Children.Add(toolbar);

        _inputRowsHost = new StackPanel { Spacing = 0 };
        _outputRowsHost = new StackPanel { Spacing = 0 };

        _inputTableColumns = new ResizableTableColumns(
            ["名称", "类型", "绑定"],
            [120, 72, 120],
            ScriptEditorTheme.PanelHeaderMinHeight,
            ScriptEditorTheme.PanelRowMinHeight);
        _outputTableColumns = new ResizableTableColumns(
            ["名称", "类型", "输出键"],
            [120, 72, 80],
            ScriptEditorTheme.PanelHeaderMinHeight,
            ScriptEditorTheme.PanelRowMinHeight);

        var inputSection = BuildVariableSection(
            "输入",
            _inputTableColumns,
            _inputRowsHost,
            BuildInputButtons());
        var outputSection = BuildVariableSection(
            "输出",
            _outputTableColumns,
            _outputRowsHost,
            BuildOutputButtons());

        var rowSplitter = CreateRowSplitter();

        var sidePanelGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto,*"),
        };
        Grid.SetRow(inputSection, 0);
        sidePanelGrid.Children.Add(inputSection);
        Grid.SetRow(rowSplitter, 1);
        sidePanelGrid.Children.Add(rowSplitter);
        Grid.SetRow(outputSection, 2);
        sidePanelGrid.Children.Add(outputSection);

        var sidePanel = new Border
        {
            Background = ScriptEditorTheme.SurfaceBackgroundBrush,
            BorderBrush = ScriptEditorTheme.BorderBrush,
            BorderThickness = new Thickness(1, 1, 0, 1),
            Padding = new Thickness(6, 6, 4, 6),
            MinWidth = 280,
            Child = sidePanelGrid,
        };

        _editor = new CSharpScriptEditorControl
        {
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _editor.SetReadOnly(readOnly);

        var editorIconBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
        };
        editorIconBar.Children.Add(CreateEditorIconButton(
            "格式化",
            ScriptEditorIcons.Format,
            !readOnly,
            async (_, _) =>
            {
                if (_editor != null)
                    await _editor.FormatDocumentAsync();
            }));
        editorIconBar.Children.Add(CreateEditorIconButton(
            "注释",
            ScriptEditorIcons.Comment,
            !readOnly,
            (_, _) => _editor?.CommentLines()));
        editorIconBar.Children.Add(CreateEditorIconButton(
            "取消注释",
            ScriptEditorIcons.Uncomment,
            !readOnly,
            (_, _) => _editor?.UncommentLines()));

        var codeToolbar = AppControls.CreateControlBar(editorIconBar, new Thickness(4, 3));
        codeToolbar.BorderThickness = new Thickness(0, 1, 1, 0);
        codeToolbar.CornerRadius = new CornerRadius(0);

        var editorHost = new Border
        {
            BorderBrush = ScriptEditorTheme.BorderBrush,
            BorderThickness = new Thickness(0, 0, 1, 1),
            Background = ScriptEditorTheme.EditorBackgroundBrush,
            Padding = new Thickness(0),
            Child = _editor,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 360,
        };
        editorHost.PointerPressed += (_, e) =>
        {
            if (!_readOnly)
                _editor.FocusEditor();
        };

        var codeColumn = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        Grid.SetRow(codeToolbar, 0);
        codeColumn.Children.Add(codeToolbar);
        Grid.SetRow(editorHost, 1);
        codeColumn.Children.Add(editorHost);

        var columnSplitter = CreateColumnSplitter();

        var editorArea = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("300,4,*"),
            MinHeight = 360,
        };
        Grid.SetColumn(sidePanel, 0);
        editorArea.Children.Add(sidePanel);
        Grid.SetColumn(columnSplitter, 1);
        editorArea.Children.Add(columnSplitter);
        Grid.SetColumn(codeColumn, 2);
        editorArea.Children.Add(codeColumn);
        Grid.SetRow(editorArea, 1);
        RootGrid.Children.Add(editorArea);

        _compileErrorBlock = new TextBlock
        {
            Foreground = Brush.Parse("#f87171"),
            FontSize = 12,
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            TextWrapping = TextWrapping.Wrap,
        };
        var compileErrorPanel = new Border
        {
            Background = ScriptEditorTheme.SurfaceBackgroundBrush,
            BorderBrush = ScriptEditorTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6),
            Margin = new Thickness(0, 6, 0, 0),
            MaxHeight = 120,
            IsVisible = false,
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock
                    {
                        Text = "编译错误",
                        Foreground = Brush.Parse("#8a9aaa"),
                        FontSize = 11,
                    },
                    new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                        MaxHeight = 90,
                        Content = _compileErrorBlock,
                    },
                },
            },
        };
        _compileErrorPanel = compileErrorPanel;
        Grid.SetRow(compileErrorPanel, 2);
        RootGrid.Children.Add(compileErrorPanel);
    }

    public void LoadFromConfig(JsonObject config)
    {
        if (_inputRowsHost == null || _outputRowsHost == null || _editor == null)
            return;

        _configRef = config;
        FlowScriptConfig.ApplyNewNodeDefaults(config);

        _inputRowsHost.Children.Clear();
        _inputRows.Clear();
        var inputs = FlowScriptConfig.GetInputs(config);
        if (inputs.Count == 0)
            AddInputRow(FlowScriptConfig.CreateDefaultInput(1));
        else
            foreach (var item in inputs)
                AddInputRow(item);

        _outputRowsHost.Children.Clear();
        _outputRows.Clear();
        var outputs = FlowScriptConfig.GetOutputs(config);
        if (outputs.Count == 0)
            AddOutputRow(FlowScriptConfig.CreateDefaultOutput(1));
        else
            foreach (var item in outputs)
                AddOutputRow(item);

        _references.Clear();
        _references.AddRange(FlowScriptConfig.GetReferences(config));

        _editor.Source = FlowScriptConfig.GetScriptSource(config);
        _editor.SetUserReferences(_references.Select(r => r.Path));
        RefreshDllStatus(config);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _editor.FocusEditor());
    }

    public void SaveToConfig(JsonObject config)
    {
        FlowScriptConfig.SetInputs(config, CollectInputs());
        foreach (var row in _inputRows)
        {
            var name = row.NameBox.Text?.Trim() ?? string.Empty;
            row.BindControl.ApplyTo(config, name);
        }

        FlowScriptConfig.SetOutputs(config, CollectOutputs());
        FlowScriptConfig.SetReferences(config, _references);
        if (_editor != null)
            config[FlowScriptConfig.ScriptSourceKey] = _editor.Source;
    }

    public bool Validate(out string? error)
    {
        error = null;
        var inputNames = new HashSet<string>(StringComparer.Ordinal);
        var outputNames = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < _inputRows.Count; i++)
        {
            var row = _inputRows[i];
            var name = row.NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                error = $"输入变量第 {i + 1} 行：名称不能为空";
                return false;
            }

            if (!inputNames.Add(name))
            {
                error = $"输入变量名称重复: {name}";
                return false;
            }

            if (!row.BindControl.Validate(out var bindError))
            {
                error = $"输入 {name}: {bindError}";
                return false;
            }
        }

        for (var i = 0; i < _outputRows.Count; i++)
        {
            var row = _outputRows[i];
            var name = row.NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                error = $"输出变量第 {i + 1} 行：名称不能为空";
                return false;
            }

            if (!outputNames.Add(name))
            {
                error = $"输出变量名称重复: {name}";
                return false;
            }
        }

        foreach (var reference in _references)
        {
            if (string.IsNullOrWhiteSpace(reference.Path))
                continue;
            if (!File.Exists(reference.Path))
            {
                error = $"引用 DLL 不存在: {reference.Path}";
                return false;
            }
        }

        return true;
    }

    private void CompileCurrentConfig()
    {
        if (_readOnly || _compileErrorBlock == null || _compileStatusBlock == null)
            return;

        if (!TryCompile(out var error))
            ShowCompileError(error ?? "编译失败");
    }

    private async Task ExportProjectAsync()
    {
        if (_owner == null || _configRef == null || _node == null || _editor == null || _compileStatusBlock == null)
            return;

        var folders = await _owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择导出目录",
            AllowMultiple = false,
        }).ConfigureAwait(true);

        if (folders.Count == 0)
            return;

        var parentDirectory = folders[0].TryGetLocalPath() ?? folders[0].Path.LocalPath;
        if (string.IsNullOrWhiteSpace(parentDirectory))
        {
            ShowCompileError("无法获取导出目录路径");
            return;
        }

        SaveToConfig(_configRef);
        _configRef[FlowScriptConfig.ScriptSourceKey] = _editor.Source;
        ClearCompileError();
        _compileStatusBlock.Text = "正在导出工程…";

        var request = FlowScriptProjectExporter.CreateRequest(
            _configRef,
            _flowId,
            _node.Id,
            _node.Title);

        var result = await Task.Run(() =>
            FlowScriptProjectExporter.Export(parentDirectory, request)).ConfigureAwait(true);

        if (!result.Success)
        {
            if (_compileStatusBlock != null)
                _compileStatusBlock.Text = "导出失败";
            ShowCompileError(result.ErrorMessage ?? "导出失败");
            return;
        }

        _compileStatusBlock.Foreground = Brush.Parse("#86efac");
        _compileStatusBlock.Text = $"已导出: {result.OutputDirectory}";
    }

    public bool TryCompile(out string? error)
    {
        error = null;
        if (_configRef == null || _node == null)
        {
            error = "配置未加载";
            return false;
        }

        SaveToConfig(_configRef);
        if (!Validate(out error))
            return false;

        ClearCompileError();
        if (_compileStatusBlock != null)
            _compileStatusBlock.Text = "编译中…";

        var result = FlowScriptConfig.CompileNode(_configRef, _flowId, _node.Id);
        if (!result.Success)
        {
            if (_compileStatusBlock != null)
                _compileStatusBlock.Text = "编译失败";
            error = result.ErrorText ?? "编译失败";
            ShowCompileError(error);
            return false;
        }

        if (_compileStatusBlock != null)
            _compileStatusBlock.Text = $"编译成功 v{result.Version}";
        RefreshDllStatus(_configRef);
        _editor?.SetUserReferences(_references.Select(r => r.Path));
        return true;
    }

    private async Task OpenReferencesWindowAsync()
    {
        if (_owner == null)
            return;

        var result = await ScriptReferencesWindow.ShowAsync(_owner, _references, _readOnly).ConfigureAwait(true);
        if (result == null || _readOnly)
            return;

        _references.Clear();
        _references.AddRange(result);
        _editor?.SetUserReferences(_references.Select(r => r.Path));

        if (_configRef != null)
            FlowScriptConfig.SetReferences(_configRef, _references);
    }

    private void RefreshDllStatus(JsonObject config)
    {
        if (_dllStatusBlock == null)
            return;

        var version = FlowScriptConfig.GetDllVersion(config);
        var relative = FlowScriptConfig.GetDllRelativePath(config);
        if (FlowScriptConfig.IsDllAvailable(config))
        {
            _dllStatusBlock.Foreground = Brush.Parse("#86efac");
            _dllStatusBlock.Text = $"当前 DLL: v{version} · {relative}";
            return;
        }

        _dllStatusBlock.Foreground = Brush.Parse("#fbbf24");
        _dllStatusBlock.Text = version > 0
            ? $"DLL 文件缺失（v{version}），请重新编译"
            : "尚未编译，运行前请点击「编译」";
    }

    private void ShowCompileError(string message)
    {
        if (_compileErrorBlock == null || _compileErrorPanel == null)
            return;
        _compileErrorBlock.Text = message;
        _compileErrorPanel.IsVisible = true;
    }

    private void ClearCompileError()
    {
        if (_compileErrorBlock == null || _compileErrorPanel == null)
            return;
        _compileErrorBlock.Text = string.Empty;
        _compileErrorPanel.IsVisible = false;
    }

    private void AddInputRow(FlowScriptVariableItem item)
    {
        if (_inputRowsHost == null || _node == null || _state == null || _owner == null || _configRef == null)
            return;

        var displayName = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : item.Key;
        var bindingKey = !string.IsNullOrWhiteSpace(item.Key) ? item.Key : displayName;

        var row = new InputRowEditor
        {
            NameBox = CreateCompactTextBox(displayName),
            TypeCombo = CreateTypeCombo(item.ValueType),
            BindControl = new FlowBindableInputControl(),
        };

        var port = new FlowInputPortDef
        {
            Key = bindingKey,
            Label = displayName,
            ValueType = FlowNodeInputBinding.FlowPortValueTypeFromScript(item.ValueType),
        };

        row.BindControl.Load(_owner, _node, _state, _readOnly, port, _configRef, compact: true);
        row.BindControl.MinHeight = ScriptEditorTheme.PanelRowMinHeight;
        row.BindControl.HorizontalAlignment = HorizontalAlignment.Stretch;
        ToolTip.SetTip(row.BindControl, "点击「绑定」连接上游变量");

        var rowHost = _inputTableColumns!.CreateRowHost(_inputRows.Count);
        var grid = ResizableTableColumns.GetRowGrid(rowHost);
        ResizableTableColumns.AddRowCell(grid, 0, row.NameBox);
        ResizableTableColumns.AddRowCell(grid, 1, row.TypeCombo);
        ResizableTableColumns.AddRowCell(grid, 2, row.BindControl);

        _inputRowsHost.Children.Add(rowHost);
        _inputRows.Add(row);
    }

    private void AddOutputRow(FlowScriptVariableItem item)
    {
        if (_outputRowsHost == null)
            return;

        var displayName = !string.IsNullOrWhiteSpace(item.Name) ? item.Name : item.Key;

        var row = new OutputRowEditor
        {
            SourceKey = item.SourceKey,
            NameBox = CreateCompactTextBox(displayName),
            TypeCombo = CreateTypeCombo(item.ValueType),
            SourceKeyLabel = ResizableTableColumns.CreateEllipsisCell(
                item.SourceKey,
                fontSize: ScriptEditorTheme.PanelFontSize),
        };

        var rowHost = _outputTableColumns!.CreateRowHost(_outputRows.Count);
        var grid = ResizableTableColumns.GetRowGrid(rowHost);
        ResizableTableColumns.AddRowCell(grid, 0, row.NameBox);
        ResizableTableColumns.AddRowCell(grid, 1, row.TypeCombo);
        ResizableTableColumns.AddRowCell(grid, 2, row.SourceKeyLabel);

        _outputRowsHost.Children.Add(rowHost);
        _outputRows.Add(row);
    }

    private IReadOnlyList<FlowScriptVariableItem> CollectInputs()
    {
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<FlowScriptVariableItem>();
        for (var i = 0; i < _inputRows.Count; i++)
        {
            var row = _inputRows[i];
            var name = row.NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
                name = $"input{i + 1}";

            if (!usedNames.Add(name))
                name = $"{name}_{i + 1}";

            result.Add(new FlowScriptVariableItem
            {
                Key = name,
                Name = name,
                ValueType = GetSelectedType(row.TypeCombo),
            });
        }

        return result;
    }

    private IReadOnlyList<FlowScriptVariableItem> CollectOutputs()
    {
        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var usedSourceKeys = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<FlowScriptVariableItem>();
        for (var i = 0; i < _outputRows.Count; i++)
        {
            var row = _outputRows[i];
            var name = row.NameBox.Text?.Trim();
            if (string.IsNullOrEmpty(name))
                name = $"output{i + 1}";

            if (!usedNames.Add(name))
                name = $"{name}_{i + 1}";

            var sourceKey = string.IsNullOrWhiteSpace(row.SourceKey) ? $"out_{i + 1}" : row.SourceKey;
            if (!usedSourceKeys.Add(sourceKey))
                sourceKey = $"out_{Guid.NewGuid():N}"[..8];

            result.Add(new FlowScriptVariableItem
            {
                Key = name,
                Name = name,
                ValueType = GetSelectedType(row.TypeCombo),
                SourceKey = sourceKey,
            });
        }

        return result;
    }

    private void RemoveSelectedInputRow()
    {
        if (_inputRows.Count == 0)
            return;
        var index = _inputRows.Count - 1;
        if (_inputRowsHost?.Children[index] is Control rowHost)
            _inputTableColumns?.RemoveRowHost(rowHost);
        _inputRowsHost?.Children.RemoveAt(index);
        _inputRows.RemoveAt(index);
    }

    private void RemoveSelectedOutputRow()
    {
        if (_outputRows.Count == 0)
            return;
        var index = _outputRows.Count - 1;
        if (_outputRowsHost?.Children[index] is Control rowHost)
            _outputTableColumns?.RemoveRowHost(rowHost);
        _outputRowsHost?.Children.RemoveAt(index);
        _outputRows.RemoveAt(index);
    }

    private static GridSplitter CreateColumnSplitter() => new()
    {
        Width = 4,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        Background = ScriptEditorTheme.BorderBrush,
        ResizeDirection = GridResizeDirection.Columns,
    };

    private static GridSplitter CreateRowSplitter() => new()
    {
        Height = 4,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Center,
        Background = ScriptEditorTheme.BorderBrush,
        ResizeDirection = GridResizeDirection.Rows,
    };

    private static Grid BuildVariableSection(
        string title,
        ResizableTableColumns tableColumns,
        Panel rowsHost,
        StackPanel actionButtons)
    {
        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
        };

        var titleBar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 4),
        };
        titleBar.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            Foreground = AppTheme.AccentHoverBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        });
        actionButtons.Spacing = 4;
        actionButtons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(actionButtons, 1);
        titleBar.Children.Add(actionButtons);
        Grid.SetRow(titleBar, 0);
        root.Children.Add(titleBar);

        Grid.SetRow(tableColumns.Header, 1);
        root.Children.Add(tableColumns.Header);

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = rowsHost,
        };
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);

        return root;
    }

    private static void AttachTextBoxTooltip(TextBox box)
    {
        void UpdateTip()
        {
            ToolTip.SetTip(box, string.IsNullOrWhiteSpace(box.Text) ? null : box.Text);
        }

        box.TextChanged += (_, _) => UpdateTip();
        UpdateTip();
    }

    private TextBox CreateCompactTextBox(string? text)
    {
        var box = new TextBox
        {
            Text = text ?? string.Empty,
            IsReadOnly = _readOnly,
            MinHeight = ScriptEditorTheme.PanelRowMinHeight,
            Padding = new Thickness(6, 4),
            FontSize = ScriptEditorTheme.PanelFontSize,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        AttachTextBoxTooltip(box);
        return box;
    }

    private StackPanel BuildInputButtons()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var add = CreateCompactToolButton("＋", !_readOnly, "添加输入");
        var remove = CreateCompactToolButton("－", !_readOnly, "删除输入");
        add.Click += (_, _) => AddInputRow(FlowScriptConfig.CreateDefaultInput(_inputRows.Count + 1));
        remove.Click += (_, _) => RemoveSelectedInputRow();
        panel.Children.Add(add);
        panel.Children.Add(remove);
        return panel;
    }

    private StackPanel BuildOutputButtons()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var add = CreateCompactToolButton("＋", !_readOnly, "添加输出");
        var remove = CreateCompactToolButton("－", !_readOnly, "删除输出");
        add.Click += (_, _) => AddOutputRow(FlowScriptConfig.CreateDefaultOutput(_outputRows.Count + 1));
        remove.Click += (_, _) => RemoveSelectedOutputRow();
        panel.Children.Add(add);
        panel.Children.Add(remove);
        return panel;
    }

    private TextBox CreateTextBox(string? text)
    {
        var box = new TextBox
        {
            Text = text ?? string.Empty,
            IsReadOnly = _readOnly,
            MinHeight = 28,
        };
        AttachTextBoxTooltip(box);
        return box;
    }

    private ComboBox CreateTypeCombo(ScriptPortValueType selected)
    {
        var items = ScriptPortValueTypeNames.All;
        var names = items.Select(ScriptPortValueTypeNames.ToName).ToList();
        var selectedName = ScriptPortValueTypeNames.ToName(selected);
        var combo = new ComboBox
        {
            ItemsSource = names,
            SelectedItem = selectedName,
            IsEnabled = !_readOnly,
            MinHeight = ScriptEditorTheme.PanelRowMinHeight,
            Padding = new Thickness(6, 4),
            FontSize = ScriptEditorTheme.PanelFontSize,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(combo, selectedName);
        combo.SelectionChanged += (_, _) => ToolTip.SetTip(combo, combo.SelectedItem?.ToString());
        return combo;
    }

    private static ScriptPortValueType GetSelectedType(ComboBox combo) =>
        ScriptPortValueTypeNames.FromName(combo.SelectedItem?.ToString());

    private static Button CreateCompactToolButton(string text, bool enabled, string tooltip)
    {
        var button = AppControls.CreateToolButton(text, enabled);
        button.MinHeight = 22;
        button.MinWidth = 22;
        button.Padding = new Thickness(6, 0);
        button.FontSize = 12;
        ToolTip.SetTip(button, tooltip);
        return button;
    }

    private static Button CreateEditorIconButton(
        string tooltip,
        Geometry iconData,
        bool enabled,
        EventHandler<RoutedEventArgs>? click)
    {
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = iconData,
            Stretch = Stretch.Uniform,
            Width = 16,
            Height = 16,
            Stroke = ScriptEditorTheme.TextSecondaryBrush,
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        var button = new Button
        {
            Content = icon,
            Width = 28,
            Height = 28,
            Padding = new Thickness(4),
            IsEnabled = enabled,
            BorderThickness = new Thickness(0),
        };
        button.Classes.Add("ghost");
        ToolTip.SetTip(button, tooltip);
        ToolTip.SetShowDelay(button, 400);
        if (click != null)
            button.Click += click;
        return button;
    }

    private sealed class InputRowEditor
    {
        public TextBox NameBox { get; init; } = null!;
        public ComboBox TypeCombo { get; init; } = null!;
        public FlowBindableInputControl BindControl { get; init; } = null!;
    }

    private sealed class OutputRowEditor
    {
        public string SourceKey { get; init; } = string.Empty;
        public TextBox NameBox { get; init; } = null!;
        public ComboBox TypeCombo { get; init; } = null!;
        public TextBlock SourceKeyLabel { get; init; } = null!;
    }
}
