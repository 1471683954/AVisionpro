using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AVisionPro.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Tags;
using Microsoft.CodeAnalysis.Text;

namespace AVisionPro.App.FlowEditor;

public sealed class CSharpScriptEditorControl : UserControl
{
    private const int SyntaxDiagnosticDelayMs = 300;
    private const int SemanticDiagnosticDelayMs = 750;
    private const int CompletionRefreshDelayMs = 150;
    private const int SignatureHelpRefreshDelayMs = 100;

    private readonly TextEditor _editor;
    private readonly Border _diagnosticsPanel;
    private readonly TextBlock _diagnosticsBlock;
    private readonly Popup _completionPopup;
    private readonly ListBox _completionList;
    private readonly Popup _signaturePopup;
    private readonly TextBlock _signatureText;
    private readonly TextBlock _signatureDocText;
    private readonly TextBlock _signatureOverloadText;
    private readonly List<CompletionListEntry> _completionEntries = [];
    private IReadOnlyList<string> _userReferences = [];
    private AdhocWorkspace? _workspace;
    private ProjectId? _projectId;
    private DocumentId? _documentId;
    private string _syncedSource = string.Empty;
    private string _referenceKey = string.Empty;
    private CancellationTokenSource? _diagnosticCts;
    private CancellationTokenSource? _completionRefreshCts;
    private CancellationTokenSource? _signatureHelpCts;
    private int _diagnosticsGeneration;
    private int _completionRequestId;
    private int _signatureHelpRequestId;
    private bool _completionSessionActive;
    private IReadOnlyList<IMethodSymbol> _signatureOverloads = [];
    private int _signatureSelectedOverload;
    private int _signatureActiveParameter;
    private bool _updatingText;
    private bool _imeComposing;

    public CSharpScriptEditorControl()
    {
        Focusable = false;

        _editor = new TextEditor
        {
            ShowLineNumbers = true,
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = ScriptEditorTheme.EditorFontSize,
            FontWeight = ScriptEditorTheme.EditorFontWeight,
            Background = ScriptEditorTheme.EditorBackgroundBrush,
            Foreground = ScriptEditorTheme.TextPrimaryBrush,
            LineNumbersForeground = ScriptEditorTheme.LineNumbersBrush,
            Focusable = true,
            IsReadOnly = false,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _editor.TextArea.Focusable = true;
        _editor.TextArea.PointerPressed += OnTextAreaPointerPressed;

        var highlighting = CSharpSyntaxHighlighting.Create();
        if (highlighting != null)
            _editor.SyntaxHighlighting = highlighting;

        _editor.TextArea.TextEntering += OnTextEntering;
        _editor.TextChanged += (_, _) =>
        {
            if (_updatingText || _imeComposing)
                return;

            ScheduleDiagnostics();

            if (_completionSessionActive || IsMemberAccessCompletionContext())
            {
                _completionSessionActive = true;
                ScheduleCompletionRefresh();
            }
            else if (CSharpScriptCodeSnippets.ShouldOfferCompletion(GetCompletionFilterPrefix()))
            {
                _completionSessionActive = true;
                ScheduleCompletionRefresh();
            }

            if (IsSignatureHelpCandidate())
                ScheduleSignatureHelpRefresh();
            else if (_signaturePopup.IsOpen)
                CloseSignatureHelp();
        };

        _diagnosticsBlock = new TextBlock
        {
            Foreground = ScriptEditorTheme.ErrorBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
        };
        _diagnosticsPanel = new Border
        {
            Background = ScriptEditorTheme.SurfaceBackgroundBrush,
            BorderBrush = ScriptEditorTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6),
            Margin = new Thickness(0, 4, 0, 0),
            MaxHeight = 140,
            IsVisible = false,
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock
                    {
                        Text = "错误列表",
                        Foreground = ScriptEditorTheme.TextMutedBrush,
                        FontSize = 11,
                    },
                    new ScrollViewer
                    {
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        MaxHeight = 110,
                        Content = _diagnosticsBlock,
                    },
                },
            },
        };

        _completionList = new ListBox
        {
            MaxHeight = 220,
            MinWidth = 260,
        };
        _completionList.Classes.Add("script-completion-list");
        _completionList.PointerReleased += (_, _) => ApplySelectedCompletion();

        _completionPopup = new Popup
        {
            PlacementTarget = _editor.TextArea.TextView,
            Placement = PlacementMode.Bottom,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Background = ScriptEditorTheme.SurfaceBackgroundBrush,
                BorderBrush = ScriptEditorTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                Child = _completionList,
            },
        };

        _signatureText = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = ScriptEditorTheme.TextPrimaryBrush,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 560,
        };
        _signatureDocText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = ScriptEditorTheme.TextMutedBrush,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 560,
            IsVisible = false,
        };
        _signatureOverloadText = new TextBlock
        {
            FontSize = 10,
            Foreground = ScriptEditorTheme.TextSecondaryBrush,
            HorizontalAlignment = HorizontalAlignment.Right,
            IsVisible = false,
        };

        _signaturePopup = new Popup
        {
            PlacementTarget = _editor.TextArea.TextView,
            Placement = PlacementMode.Top,
            IsLightDismissEnabled = false,
            Child = new Border
            {
                Background = ScriptEditorTheme.SurfaceBackgroundBrush,
                BorderBrush = ScriptEditorTheme.BorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        _signatureOverloadText,
                        _signatureText,
                        _signatureDocText,
                    },
                },
            },
        };

        var root = new Grid
        {
            Background = ScriptEditorTheme.EditorBackgroundBrush,
            RowDefinitions = new RowDefinitions("*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        Grid.SetRow(_editor, 0);
        Grid.SetRow(_diagnosticsPanel, 1);
        root.Children.Add(_editor);
        root.Children.Add(_diagnosticsPanel);
        root.Children.Add(_completionPopup);
        root.Children.Add(_signaturePopup);
        Content = root;

        // 隧道阶段拦截，避免 AvaloniaEdit 先处理方向键移动光标
        _editor.TextArea.AddHandler(InputElement.KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        _editor.TextArea.AddHandler(InputElement.KeyDownEvent, OnImeKeyDown, RoutingStrategies.Tunnel);
        _editor.TextArea.TextEntered += OnTextEntered;
        _editor.TextArea.TextInputMethodClientRequested += OnTextInputMethodClientRequested;
        InitializeWorkspace();
    }

    public string Source
    {
        get => _editor.Text;
        set
        {
            _updatingText = true;
            _editor.Text = value ?? string.Empty;
            _updatingText = false;
            EnsureProject(forceRebuild: true);
            SyncDocumentText();
            ScheduleDiagnostics(force: true);
        }
    }

    public void SetReadOnly(bool readOnly) => _editor.IsReadOnly = readOnly;

    public void FocusEditor()
    {
        _editor.TextArea.Focus(NavigationMethod.Pointer);
        if (_editor.TextArea.Document.TextLength > 0)
            _editor.TextArea.Caret.BringCaretToView();
    }

    public void SetUserReferences(IEnumerable<string> paths)
    {
        _userReferences = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        EnsureProject(forceRebuild: true);
        SyncDocumentText();
    }

    public async Task FormatDocumentAsync()
    {
        if (_editor.IsReadOnly)
            return;

        var document = GetCurrentDocument();
        if (document == null || _workspace == null)
            return;

        var originalText = _editor.Text;
        var caretOffset = _editor.CaretOffset;

        Document formattedDocument;
        try
        {
            formattedDocument = await Task.Run(async () =>
                await Formatter.FormatAsync(document).ConfigureAwait(false)).ConfigureAwait(true);
        }
        catch
        {
            return;
        }

        var formattedText = (await formattedDocument.GetTextAsync().ConfigureAwait(true)).ToString();
        formattedText = MergePreservingCommentLines(originalText, formattedText);
        ApplyEditorText(formattedText, caretOffset);
    }

    public void CommentLines() => ApplyLineComment(add: true);

    public void UncommentLines() => ApplyLineComment(add: false);

    private void ApplyLineComment(bool add)
    {
        if (_editor.IsReadOnly)
            return;

        var document = _editor.Document;
        if (document.TextLength == 0)
            return;

        var selectionStart = _editor.SelectionStart;
        var selectionEnd = selectionStart + Math.Max(_editor.SelectionLength, 0);
        if (_editor.SelectionLength == 0)
            selectionEnd = selectionStart;

        var startLine = document.GetLineByOffset(Math.Clamp(selectionStart, 0, document.TextLength));
        var endLine = document.GetLineByOffset(Math.Clamp(selectionEnd, 0, document.TextLength));

        _updatingText = true;
        try
        {
            for (var lineNumber = endLine.LineNumber; lineNumber >= startLine.LineNumber; lineNumber--)
            {
                var line = document.GetLineByNumber(lineNumber);
                var text = document.GetText(line);
                if (string.IsNullOrWhiteSpace(text))
                    continue;

                var updated = add ? AddLineComment(text) : RemoveLineComment(text);
                if (!string.Equals(text, updated, StringComparison.Ordinal))
                    document.Replace(line.Offset, line.Length, updated);
            }

            _editor.CaretOffset = Math.Clamp(selectionStart, 0, document.TextLength);
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        SyncDocumentText();
        ScheduleDiagnostics(force: true);
    }

    private void ApplyEditorText(string text, int preferredCaretOffset)
    {
        _updatingText = true;
        try
        {
            _editor.Text = text;
            _editor.CaretOffset = Math.Clamp(preferredCaretOffset, 0, _editor.Document.TextLength);
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        SyncDocumentText();
        ScheduleDiagnostics(force: true);
    }

    private static string MergePreservingCommentLines(string original, string formatted)
    {
        var originalLines = SplitSourceLines(original);
        var formattedLines = SplitSourceLines(formatted);

        if (originalLines.Length == formattedLines.Length)
        {
            for (var i = 0; i < originalLines.Length; i++)
            {
                if (IsLineCommentOnly(originalLines[i]))
                    formattedLines[i] = originalLines[i];
            }

            return JoinSourceLines(formattedLines);
        }

        var result = new List<string>(originalLines.Length);
        var formattedIndex = 0;
        foreach (var originalLine in originalLines)
        {
            if (IsLineCommentOnly(originalLine))
            {
                result.Add(originalLine);
                continue;
            }

            while (formattedIndex < formattedLines.Length && IsLineCommentOnly(formattedLines[formattedIndex]))
                formattedIndex++;

            if (formattedIndex < formattedLines.Length)
                result.Add(formattedLines[formattedIndex++]);
            else
                result.Add(originalLine);
        }

        while (formattedIndex < formattedLines.Length)
        {
            if (!IsLineCommentOnly(formattedLines[formattedIndex]))
                result.Add(formattedLines[formattedIndex]);
            formattedIndex++;
        }

        return JoinSourceLines(result);
    }

    private static string[] SplitSourceLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static string JoinSourceLines(IReadOnlyList<string> lines) =>
        string.Join('\n', lines);

    private static bool IsLineCommentOnly(string lineText)
    {
        if (string.IsNullOrWhiteSpace(lineText))
            return false;

        return lineText.TrimStart().StartsWith("//", StringComparison.Ordinal);
    }

    private static string AddLineComment(string lineText)
    {
        var leadingLength = lineText.Length - lineText.TrimStart().Length;
        return lineText[..leadingLength] + "//" + lineText[leadingLength..];
    }

    private static string RemoveLineComment(string lineText)
    {
        if (!IsLineCommentOnly(lineText))
            return lineText;

        var leadingLength = lineText.Length - lineText.TrimStart().Length;
        var codeStart = lineText[leadingLength..];
        var after = codeStart[2..];
        if (after.StartsWith(' '))
            after = after[1..];

        return lineText[..leadingLength] + after;
    }

    private void OnTextAreaPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_editor.IsReadOnly)
            return;

        _editor.TextArea.Focus(NavigationMethod.Pointer);
    }

    private void InitializeWorkspace()
    {
        var host = MefHostServices.Create(MefHostServices.DefaultAssemblies);
        _workspace = new AdhocWorkspace(host);
        EnsureProject(forceRebuild: true);
        SyncDocumentText();
    }

    private string BuildReferenceKey() =>
        string.Join('|', _userReferences.Order(StringComparer.OrdinalIgnoreCase));

    private void EnsureProject(bool forceRebuild = false)
    {
        if (_workspace == null)
            return;

        var refKey = BuildReferenceKey();
        if (!forceRebuild && _projectId != null && refKey == _referenceKey)
            return;

        var previousProjectId = _projectId;
        _referenceKey = refKey;
        _projectId = ProjectId.CreateNewId();
        _documentId = DocumentId.CreateNewId(_projectId);

        var references = FlowScriptReferenceResolver.BuildEditorReferences(_userReferences);
        var projectInfo = ProjectInfo.Create(
                _projectId,
                VersionStamp.Create(),
                "FlowScriptEditor",
                "FlowScriptEditor",
                LanguageNames.CSharp)
            .WithMetadataReferences(references)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var documentInfo = DocumentInfo.Create(
            _documentId,
            "ScriptModule.cs",
            sourceCodeKind: SourceCodeKind.Regular);

        var solution = _workspace.CurrentSolution;
        if (previousProjectId != null && solution.GetProject(previousProjectId) != null)
            solution = solution.RemoveProject(previousProjectId);

        solution = solution.AddProject(projectInfo).AddDocument(documentInfo);
        _workspace.TryApplyChanges(solution);
        _syncedSource = string.Empty;
    }

    private void SyncDocumentText()
    {
        if (_workspace == null || _documentId == null)
            return;

        var text = _editor.Text;
        if (text == _syncedSource)
            return;

        var solution = _workspace.CurrentSolution.WithDocumentText(_documentId, SourceText.From(text));
        if (_workspace.TryApplyChanges(solution))
            _syncedSource = text;
    }

    private Document? GetCurrentDocument()
    {
        if (_workspace == null || _documentId == null)
            return null;

        SyncDocumentText();
        return _workspace.CurrentSolution.GetDocument(_documentId);
    }

    private void ScheduleDiagnostics(bool force = false)
    {
        _diagnosticCts?.Cancel();
        _diagnosticCts?.Dispose();
        _diagnosticCts = new CancellationTokenSource();
        var token = _diagnosticCts.Token;
        var generation = Interlocked.Increment(ref _diagnosticsGeneration);

        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                if (!force)
                    await Task.Delay(SyntaxDiagnosticDelayMs, token).ConfigureAwait(true);

                if (token.IsCancellationRequested || generation != _diagnosticsGeneration)
                    return;

                var sourceText = _editor.Text;
                var syntaxMessages = await Task.Run(
                    () => CollectSyntaxDiagnostics(sourceText),
                    token).ConfigureAwait(true);

                if (token.IsCancellationRequested || generation != _diagnosticsGeneration)
                    return;

                ApplyDiagnosticMessages(syntaxMessages);

                if (!force)
                {
                    var semanticDelay = Math.Max(0, SemanticDiagnosticDelayMs - SyntaxDiagnosticDelayMs);
                    await Task.Delay(semanticDelay, token).ConfigureAwait(true);
                }

                if (token.IsCancellationRequested || generation != _diagnosticsGeneration)
                    return;

                SyncDocumentText();
                var document = _workspace?.CurrentSolution.GetDocument(_documentId);
                if (document == null)
                    return;

                var semanticMessages = await Task.Run(async () =>
                    await CollectSemanticDiagnosticsAsync(document, token).ConfigureAwait(false),
                    token).ConfigureAwait(true);

                if (token.IsCancellationRequested || generation != _diagnosticsGeneration)
                    return;

                ApplyDiagnosticMessages(semanticMessages);
            }
            catch (OperationCanceledException)
            {
            }
        }, DispatcherPriority.Background);
    }

    private static IReadOnlyList<string> CollectSyntaxDiagnostics(string sourceText)
    {
        if (string.IsNullOrEmpty(sourceText))
            return [];

        var syntaxTree = CSharpSyntaxTree.ParseText(
            sourceText,
            new CSharpParseOptions(LanguageVersion.Latest));

        return syntaxTree.GetDiagnostics()
            .Where(d => d.Severity >= DiagnosticSeverity.Error)
            .Select(FormatDiagnostic)
            .Distinct(StringComparer.Ordinal)
            .Take(20)
            .ToList();
    }

    private static async Task<IReadOnlyList<string>> CollectSemanticDiagnosticsAsync(
        Document document,
        CancellationToken token)
    {
        var syntaxTree = await document.GetSyntaxTreeAsync().ConfigureAwait(false);
        if (syntaxTree == null)
            return [];

        var semanticModel = await document.GetSemanticModelAsync().ConfigureAwait(false);
        if (semanticModel == null)
            return [];

        if (token.IsCancellationRequested)
            return [];

        var diagnostics = syntaxTree.GetDiagnostics()
            .Concat(semanticModel.GetDiagnostics())
            .Where(d => d.Severity >= DiagnosticSeverity.Error)
            .OrderBy(d => d.Location.SourceTree == syntaxTree ? d.Location.SourceSpan.Start : int.MaxValue)
            .ThenBy(d => d.Id, StringComparer.Ordinal)
            .Select(FormatDiagnostic)
            .Distinct(StringComparer.Ordinal)
            .Take(20)
            .ToList();

        return diagnostics;
    }

    private static string FormatDiagnostic(Diagnostic diagnostic)
    {
        var lineSpan = diagnostic.Location.GetLineSpan();
        var line = lineSpan.StartLinePosition.Line + 1;
        var column = lineSpan.StartLinePosition.Character + 1;
        var severity = diagnostic.Severity == DiagnosticSeverity.Error ? "错误" : "警告";
        return $"第 {line} 行, 第 {column} 列 · {severity} {diagnostic.Id}: {diagnostic.GetMessage()}";
    }

    private void ApplyDiagnosticMessages(IReadOnlyList<string> messages)
    {
        if (messages.Count == 0)
        {
            _diagnosticsBlock.Text = string.Empty;
            _diagnosticsPanel.IsVisible = false;
            return;
        }

        _diagnosticsBlock.Text = string.Join(Environment.NewLine, messages);
        _diagnosticsPanel.IsVisible = true;
    }

    private bool IsSignatureHelpCandidate()
    {
        if (_signaturePopup.IsOpen)
            return true;

        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        if (offset <= 0 || document.TextLength == 0)
            return false;

        var depth = 0;
        for (var index = offset - 1; index >= 0; index--)
        {
            var ch = document.GetCharAt(index);
            if (ch == ')')
            {
                depth++;
                continue;
            }

            if (ch == '(')
            {
                if (depth == 0)
                    return true;

                depth--;
                continue;
            }

            if (depth == 0 && (ch == ';' || ch == '{' || ch == '}' || ch == '\n' || ch == '\r'))
                return false;
        }

        return false;
    }

    private void ScheduleCompletionRefresh(bool immediate = false)
    {
        _completionRefreshCts?.Cancel();
        _completionRefreshCts?.Dispose();
        _completionRefreshCts = new CancellationTokenSource();
        var token = _completionRefreshCts.Token;
        var requestId = Interlocked.Increment(ref _completionRequestId);

        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                if (!immediate)
                    await Task.Delay(CompletionRefreshDelayMs, token).ConfigureAwait(true);

                if (token.IsCancellationRequested)
                    return;

                await ShowCompletionAsync(requestId, closeIfEmpty: true).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
        }, DispatcherPriority.Background);
    }

    private bool IsMemberAccessCompletionContext()
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        if (offset <= 0)
            return false;

        var index = offset - 1;
        while (index >= 0 && IsFilterCharacter(document.GetCharAt(index)))
            index--;

        return index >= 0 && document.GetCharAt(index) == '.';
    }

    private string GetCompletionFilterPrefix()
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        if (offset <= 0)
            return string.Empty;

        var start = offset;
        while (start > 0 && IsFilterCharacter(document.GetCharAt(start - 1)))
            start--;

        return document.GetText(start, offset - start);
    }

    private static bool IsFilterCharacter(char c) =>
        char.IsLetterOrDigit(c) || c == '_';

    private static IReadOnlyList<CompletionItem> OrderCompletionItems(
        IEnumerable<CompletionItem> items,
        string filterPrefix)
    {
        var list = items.ToList();
        if (string.IsNullOrEmpty(filterPrefix))
            return list;

        return list
            .Select(item => (Item: item, Score: ScoreCompletionItem(item, filterPrefix)))
            .Where(entry => entry.Score > 0)
            .OrderByDescending(entry => entry.Score)
            .ThenBy(entry => entry.Item.SortText ?? entry.Item.DisplayText, StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Item)
            .ToList();
    }

    private static int ScoreCompletionItem(CompletionItem item, string filterPrefix)
    {
        var filter = filterPrefix.ToLowerInvariant();
        var display = (item.DisplayText ?? string.Empty).ToLowerInvariant();
        var filterText = (item.FilterText ?? item.DisplayText ?? string.Empty).ToLowerInvariant();

        if (display.StartsWith(filter, StringComparison.Ordinal) || filterText.StartsWith(filter, StringComparison.Ordinal))
            return 100 - Math.Min(display.Length, 99);

        if (display.Contains(filter, StringComparison.Ordinal) || filterText.Contains(filter, StringComparison.Ordinal))
            return 40;

        return 0;
    }

    private void CloseCompletion()
    {
        _completionPopup.IsOpen = false;
        _completionSessionActive = false;
        _completionEntries.Clear();
        _completionList.ItemsSource = null;
    }

    private void ScheduleSignatureHelpRefresh(bool immediate = false)
    {
        _signatureHelpCts?.Cancel();
        _signatureHelpCts?.Dispose();
        _signatureHelpCts = new CancellationTokenSource();
        var token = _signatureHelpCts.Token;
        var requestId = Interlocked.Increment(ref _signatureHelpRequestId);

        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                if (!immediate)
                    await Task.Delay(SignatureHelpRefreshDelayMs, token).ConfigureAwait(true);

                if (token.IsCancellationRequested)
                    return;

                await ShowSignatureHelpAsync(requestId, closeIfEmpty: true).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
        }, DispatcherPriority.Background);
    }

    private void CloseSignatureHelp()
    {
        _signaturePopup.IsOpen = false;
        _signatureOverloads = [];
        _signatureSelectedOverload = 0;
        _signatureActiveParameter = 0;
        _signatureText.Inlines?.Clear();
        _signatureDocText.Text = string.Empty;
        _signatureDocText.IsVisible = false;
        _signatureOverloadText.IsVisible = false;
    }

    private async Task ShowSignatureHelpAsync(int? expectedRequestId = null, bool closeIfEmpty = false)
    {
        if (_editor.IsReadOnly)
            return;

        var requestId = expectedRequestId ?? Interlocked.Increment(ref _signatureHelpRequestId);
        var document = GetCurrentDocument();
        if (document == null)
            return;

        var position = _editor.CaretOffset;
        SignatureHelpContext? context = null;
        try
        {
            context = await Task.Run(async () =>
                await BuildSignatureHelpContextAsync(document, position).ConfigureAwait(false)).ConfigureAwait(true);
        }
        catch
        {
            if (closeIfEmpty)
                CloseSignatureHelp();
            return;
        }

        if (expectedRequestId.HasValue && expectedRequestId.Value != _signatureHelpRequestId)
            return;

        if (context == null)
        {
            if (closeIfEmpty)
                CloseSignatureHelp();
            return;
        }

        _signatureOverloads = context.Overloads;
        _signatureSelectedOverload = _signaturePopup.IsOpen
            ? Math.Clamp(_signatureSelectedOverload, 0, context.Overloads.Count - 1)
            : context.SelectedOverloadIndex;
        _signatureActiveParameter = context.ActiveParameterIndex;
        UpdateSignatureDisplay();
        PositionPopupAtCaret(_signaturePopup, aboveCaret: true);
        _signaturePopup.IsOpen = true;
    }

    private static async Task<SignatureHelpContext?> BuildSignatureHelpContextAsync(Document document, int position)
    {
        var semanticModel = await document.GetSemanticModelAsync().ConfigureAwait(false);
        var syntaxRoot = await document.GetSyntaxRootAsync().ConfigureAwait(false);
        if (semanticModel == null || syntaxRoot == null)
            return null;

        if (!TryGetSignatureInvocation(syntaxRoot, position, out var argumentList, out var invocableNode))
            return null;

        var symbolInfo = semanticModel.GetSymbolInfo(invocableNode);
        var method = symbolInfo.Symbol as IMethodSymbol ?? symbolInfo.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
        if (method == null)
            return null;

        var overloads = GetOverloadCandidates(method);
        if (overloads.Count == 0)
            return null;

        var selectedIndex = 0;
        for (var i = 0; i < overloads.Count; i++)
        {
            if (SymbolEqualityComparer.Default.Equals(overloads[i], method))
            {
                selectedIndex = i;
                break;
            }
        }

        var activeParameter = GetActiveArgumentIndex(argumentList, position);
        return new SignatureHelpContext(overloads, selectedIndex, activeParameter);
    }

    private static bool TryGetSignatureInvocation(
        SyntaxNode root,
        int position,
        out ArgumentListSyntax argumentList,
        out SyntaxNode invocableNode)
    {
        argumentList = null!;
        invocableNode = null!;

        var token = root.FindToken(position);
        if (token.Parent == null)
            return false;

        foreach (var node in token.Parent.AncestorsAndSelf())
        {
            switch (node)
            {
                case InvocationExpressionSyntax { ArgumentList: { } invocationArgs } invocation
                    when IsPositionInsideArgumentList(invocationArgs, position):
                    argumentList = invocationArgs;
                    invocableNode = invocation;
                    return true;
                case ObjectCreationExpressionSyntax { ArgumentList: { } creationArgs } creation
                    when IsPositionInsideArgumentList(creationArgs, position):
                    argumentList = creationArgs;
                    invocableNode = creation;
                    return true;
            }
        }

        return false;
    }

    private static bool IsPositionInsideArgumentList(ArgumentListSyntax argumentList, int position)
    {
        if (position < argumentList.OpenParenToken.SpanStart)
            return false;

        return position <= argumentList.CloseParenToken.Span.End;
    }

    private static int GetActiveArgumentIndex(ArgumentListSyntax argumentList, int position)
    {
        if (position <= argumentList.OpenParenToken.Span.End)
            return 0;

        if (argumentList.Arguments.Count == 0)
            return 0;

        if (position >= argumentList.CloseParenToken.SpanStart)
            return argumentList.Arguments.Count - 1;

        var index = 0;
        foreach (var argument in argumentList.Arguments)
        {
            if (position <= argument.Span.End)
                return index;

            index++;
        }

        return Math.Max(0, argumentList.Arguments.Count - 1);
    }

    private static IReadOnlyList<IMethodSymbol> GetOverloadCandidates(IMethodSymbol method)
    {
        var candidate = method.ReducedFrom ?? method;
        var containingType = candidate.ContainingType;
        if (containingType != null)
        {
            var overloads = containingType.GetMembers(candidate.Name)
                .OfType<IMethodSymbol>()
                .Where(m => m.MethodKind == candidate.MethodKind)
                .Where(m => m.TypeParameters.Length == candidate.TypeParameters.Length)
                .OrderBy(m => m.Parameters.Length)
                .ToList();

            if (overloads.Count > 0)
                return overloads;
        }

        return [candidate];
    }

    private void UpdateSignatureDisplay()
    {
        if (_signatureOverloads.Count == 0)
            return;

        var selectedIndex = Math.Clamp(_signatureSelectedOverload, 0, _signatureOverloads.Count - 1);
        var method = _signatureOverloads[selectedIndex];
        var activeParameter = Math.Clamp(
            _signatureActiveParameter,
            0,
            Math.Max(0, method.Parameters.Length - 1));

        _signatureText.Inlines?.Clear();
        AppendSignatureRun(method.ReturnType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), false);
        AppendSignatureRun(" ", false);
        AppendSignatureRun(method.Name, false);
        AppendSignatureRun("(", false);

        for (var i = 0; i < method.Parameters.Length; i++)
        {
            if (i > 0)
                AppendSignatureRun(", ", false);

            var parameter = method.Parameters[i];
            var parameterText = BuildParameterDisplayText(parameter);
            AppendSignatureRun(parameterText, i == activeParameter);
        }

        AppendSignatureRun(")", false);

        if (method.Parameters.Length > 0 && activeParameter < method.Parameters.Length)
        {
            var parameter = method.Parameters[activeParameter];
            _signatureDocText.Text = $"{parameter.Name}: {parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}";
            _signatureDocText.IsVisible = true;
        }
        else
        {
            _signatureDocText.Text = string.Empty;
            _signatureDocText.IsVisible = false;
        }

        if (_signatureOverloads.Count > 1)
        {
            _signatureOverloadText.Text = $"重载 {selectedIndex + 1} / {_signatureOverloads.Count}  (↑↓ 切换)";
            _signatureOverloadText.IsVisible = true;
        }
        else
        {
            _signatureOverloadText.IsVisible = false;
        }
    }

    private static string BuildParameterDisplayText(IParameterSymbol parameter)
    {
        var text = parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
        if (!string.IsNullOrWhiteSpace(parameter.Name))
            text += " " + parameter.Name;

        if (parameter.IsOptional)
            text += " = default";

        return text;
    }

    private void AppendSignatureRun(string text, bool highlight)
    {
        _signatureText.Inlines ??= new InlineCollection();
        _signatureText.Inlines.Add(new Run(text)
        {
            Foreground = highlight ? ScriptEditorTheme.AccentBrush : ScriptEditorTheme.TextPrimaryBrush,
            FontWeight = FontWeight.Bold,
        });
    }

    private async Task TriggerCompletionAsync()
    {
        _completionSessionActive = true;
        await ShowCompletionAsync(closeIfEmpty: false).ConfigureAwait(true);
    }

    private void ChangeSignatureOverload(int delta)
    {
        if (_signatureOverloads.Count <= 1)
            return;

        var count = _signatureOverloads.Count;
        _signatureSelectedOverload = (_signatureSelectedOverload + delta + count) % count;
        UpdateSignatureDisplay();
    }

    private sealed record SignatureHelpContext(
        IReadOnlyList<IMethodSymbol> Overloads,
        int SelectedOverloadIndex,
        int ActiveParameterIndex);

    private async void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter
            && e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            && !e.KeyModifiers.HasFlag(KeyModifiers.Control)
            && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            if (!_editor.IsReadOnly)
            {
                CloseCompletion();
                CloseSignatureHelp();
                e.Handled = true;
                InsertSemicolonAndNewLine();
            }

            return;
        }

        if (_completionPopup.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    CloseCompletion();
                    e.Handled = true;
                    return;
                case Key.Enter:
                case Key.Tab:
                    ApplySelectedCompletion();
                    e.Handled = true;
                    return;
                case Key.Up:
                    MoveCompletionSelection(-1);
                    e.Handled = true;
                    return;
                case Key.Down:
                    MoveCompletionSelection(1);
                    e.Handled = true;
                    return;
            }
        }

        if (_signaturePopup.IsOpen && !_completionPopup.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    CloseSignatureHelp();
                    e.Handled = true;
                    return;
                case Key.Up:
                    ChangeSignatureOverload(-1);
                    e.Handled = true;
                    return;
                case Key.Down:
                    ChangeSignatureOverload(1);
                    e.Handled = true;
                    return;
            }
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Key == Key.J)
        {
            e.Handled = true;
            await TriggerCompletionAsync().ConfigureAwait(true);
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Alt) && e.Key == Key.Space)
        {
            e.Handled = true;
            await TriggerCompletionAsync().ConfigureAwait(true);
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)
            && !e.KeyModifiers.HasFlag(KeyModifiers.Alt)
            && e.Key == Key.Space)
        {
            e.Handled = true;
            await TriggerCompletionAsync().ConfigureAwait(true);
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control | KeyModifiers.Shift) && e.Key == Key.Space)
        {
            e.Handled = true;
            await ShowSignatureHelpAsync(closeIfEmpty: false).ConfigureAwait(true);
        }
    }

    private void InsertSemicolonAndNewLine()
    {
        var document = _editor.Document;
        if (document.TextLength == 0)
        {
            InsertNewIndentedLine(0, string.Empty);
            return;
        }

        var caretOffset = _editor.CaretOffset;
        var line = document.GetLineByOffset(Math.Clamp(caretOffset, 0, document.TextLength));
        var lineText = document.GetText(line);
        var logicalText = lineText.TrimEnd();

        _updatingText = true;
        try
        {
            if (ShouldAppendSemicolonForLine(logicalText))
            {
                var semicolonOffset = line.Offset + logicalText.Length;
                document.Insert(semicolonOffset, ";");
                if (caretOffset >= semicolonOffset)
                    caretOffset++;
            }

            line = document.GetLineByOffset(Math.Clamp(caretOffset, 0, document.TextLength));
            InsertNewIndentedLine(line.EndOffset, GetLeadingWhitespace(lineText));
        }
        finally
        {
            _updatingText = false;
        }

        SyncDocumentText();
        ScheduleDiagnostics();
    }

    private void InsertNewIndentedLine(int offset, string indent)
    {
        var document = _editor.Document;
        var newline = document.Text.Contains("\r\n", StringComparison.Ordinal)
            ? "\r\n"
            : "\n";
        var suffix = newline + indent;
        document.Insert(offset, suffix);
        _editor.CaretOffset = offset + suffix.Length;
        _editor.TextArea.Caret.BringCaretToView();
    }

    private static bool ShouldAppendSemicolonForLine(string trimmedLineText)
    {
        if (string.IsNullOrWhiteSpace(trimmedLineText))
            return false;

        var trimmed = trimmedLineText.Trim();
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
            return false;

        if (trimmed.StartsWith("#", StringComparison.Ordinal))
            return false;

        return trimmed[^1] switch
        {
            ';' or '{' or '}' or ':' or ',' => false,
            _ => true,
        };
    }

    private void MoveCompletionSelection(int delta)
    {
        if (_completionList.ItemCount == 0)
            return;

        var next = _completionList.SelectedIndex + delta;
        if (next < 0)
            next = _completionList.ItemCount - 1;
        if (next >= _completionList.ItemCount)
            next = 0;

        _completionList.SelectedIndex = next;
        _completionList.ScrollIntoView(next);
    }

    private void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        _imeComposing = false;

        if (string.IsNullOrEmpty(e.Text))
            return;

        if (e.Text == ".")
        {
            _completionSessionActive = true;
            ScheduleCompletionRefresh(immediate: true);
            return;
        }

        if (e.Text is "(" or ",")
        {
            ScheduleSignatureHelpRefresh(immediate: true);
            return;
        }

        if (e.Text == ")")
        {
            CloseSignatureHelp();
            return;
        }

        if (_completionSessionActive || IsMemberAccessCompletionContext())
        {
            if (ShouldCloseCompletionOnInput(e.Text))
                CloseCompletion();
        }
    }

    private void OnTextEntering(object? sender, TextInputEventArgs e)
    {
        if (_editor.IsReadOnly || string.IsNullOrEmpty(e.Text))
            return;

        if (_completionPopup.IsOpen && e.Text is "\n" or "\r")
        {
            ApplySelectedCompletion();
            e.Handled = true;
            return;
        }

        if (TryNormalizeImePunctuation(e))
            return;

        if (TryHandleParenthesisPairing(e))
            return;

        if (TryHandleQuotePairing(e))
            return;
    }

    private void OnTextInputMethodClientRequested(object? sender, TextInputMethodClientRequestedEventArgs e)
    {
        if (e.Client == null)
            return;

        e.Client.ResetRequested += (_, _) => _imeComposing = false;
    }

    private void OnImeKeyDown(object? sender, KeyEventArgs e)
    {
        if (!InputMethod.GetIsInputMethodEnabled(_editor.TextArea))
            return;

        if (e.Key is Key.ImeProcessed or Key.DeadCharProcessed)
            _imeComposing = true;
    }

    private bool TryNormalizeImePunctuation(TextInputEventArgs e)
    {
        if (e.Text == "\uFF08")
        {
            e.Handled = true;
            RemoveImeAutoInsertedChineseCloseParen();
            HandleParenthesisInsert('(');
            return true;
        }

        if (e.Text == "\uFF09")
        {
            e.Handled = true;
            HandleParenthesisClose(')');
            return true;
        }

        if (e.Text is "\u201C" or "\uFF02")
        {
            e.Handled = true;
            RemoveImeAutoInsertedChineseCloseQuote();
            HandleQuoteInsert('"');
            return true;
        }

        if (e.Text == "\u201D")
        {
            e.Handled = true;
            HandleQuoteClose('"');
            return true;
        }

        var replacement = e.Text switch
        {
            "\u3002" => ".",
            "\uFF0C" => ",",
            _ => null,
        };

        if (replacement == null)
            return false;

        e.Handled = true;
        InsertTextAtCaret(replacement);
        HandlePostInsertEffects(replacement);
        return true;
    }

    private void RemoveImeAutoInsertedChineseCloseQuote()
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        if (offset >= document.TextLength)
            return;

        var ch = document.GetCharAt(offset);
        if (ch is not ('\u201D' or '\uFF02'))
            return;

        _updatingText = true;
        try
        {
            document.Remove(offset, 1);
        }
        finally
        {
            _updatingText = false;
        }
    }

    private void RemoveImeAutoInsertedChineseCloseParen()
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        if (offset >= document.TextLength || document.GetCharAt(offset) != '\uFF09')
            return;

        _updatingText = true;
        try
        {
            document.Remove(offset, 1);
        }
        finally
        {
            _updatingText = false;
        }
    }

    private bool TryHandleParenthesisPairing(TextInputEventArgs e)
    {
        if (e.Text == "(")
        {
            e.Handled = true;
            HandleParenthesisInsert('(');
            return true;
        }

        if (e.Text == ")")
        {
            e.Handled = true;
            HandleParenthesisClose(')');
            return true;
        }

        return false;
    }

    private void HandleParenthesisInsert(char openParen)
    {
        const char closeParen = ')';
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        var selectionLength = _editor.SelectionLength;

        if (selectionLength == 0
            && offset < document.TextLength
            && document.GetCharAt(offset) == closeParen
            && !IsEscapedPosition(offset))
        {
            _updatingText = true;
            try
            {
                _editor.CaretOffset = offset + 1;
            }
            finally
            {
                _updatingText = false;
            }

            CloseSignatureHelp();
            return;
        }

        var inner = selectionLength > 0
            ? document.GetText(_editor.SelectionStart, selectionLength)
            : string.Empty;
        var insertOffset = selectionLength > 0 ? _editor.SelectionStart : offset;
        var insertText = $"{openParen}{inner}{closeParen}";

        _updatingText = true;
        try
        {
            document.Replace(insertOffset, selectionLength, insertText);
            _editor.CaretOffset = insertOffset + 1 + inner.Length;
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        ScheduleDiagnostics();
        ScheduleSignatureHelpRefresh(immediate: true);
        if (_completionSessionActive || IsMemberAccessCompletionContext())
            CloseCompletion();
    }

    private void HandleParenthesisClose(char closeParen)
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;

        if (offset < document.TextLength
            && document.GetCharAt(offset) == closeParen
            && !IsEscapedPosition(offset))
        {
            _updatingText = true;
            try
            {
                _editor.CaretOffset = offset + 1;
            }
            finally
            {
                _updatingText = false;
            }

            CloseSignatureHelp();
            return;
        }

        InsertTextAtCaret(closeParen.ToString());
        CloseSignatureHelp();
    }

    private bool TryHandleQuotePairing(TextInputEventArgs e)
    {
        if (e.Text is not ("\"" or "'"))
            return false;

        e.Handled = true;
        HandleQuoteInsert(e.Text[0]);
        return true;
    }

    private void HandleQuoteInsert(char quote)
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;
        var selectionLength = _editor.SelectionLength;

        if (selectionLength == 0
            && offset < document.TextLength
            && !IsEscapedPosition(offset))
        {
            var next = document.GetCharAt(offset);
            if (next == quote || next is '\u201D' or '\uFF02')
            {
                _updatingText = true;
                try
                {
                    _editor.CaretOffset = offset + 1;
                }
                finally
                {
                    _updatingText = false;
                }

                return;
            }
        }

        var inner = selectionLength > 0
            ? document.GetText(_editor.SelectionStart, selectionLength)
            : string.Empty;
        var insertOffset = selectionLength > 0 ? _editor.SelectionStart : offset;
        var insertText = quote + inner + quote;

        _updatingText = true;
        try
        {
            document.Replace(insertOffset, selectionLength, insertText);
            _editor.CaretOffset = insertOffset + 1 + inner.Length;
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        ScheduleDiagnostics();
        if (_completionSessionActive || IsMemberAccessCompletionContext())
            CloseCompletion();
    }

    private void HandleQuoteClose(char quote)
    {
        var document = _editor.Document;
        var offset = _editor.CaretOffset;

        if (offset < document.TextLength && !IsEscapedPosition(offset))
        {
            var ch = document.GetCharAt(offset);
            if (ch == quote || ch is '\u201D' or '\uFF02')
            {
                _updatingText = true;
                try
                {
                    _editor.CaretOffset = offset + 1;
                }
                finally
                {
                    _updatingText = false;
                }

                return;
            }
        }

        InsertTextAtCaret(quote.ToString());
    }

    private void InsertTextAtCaret(string text)
    {
        var offset = _editor.CaretOffset;
        _updatingText = true;
        try
        {
            _editor.Document.Insert(offset, text);
            _editor.CaretOffset = offset + text.Length;
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        ScheduleDiagnostics();
    }

    private void HandlePostInsertEffects(string text)
    {
        switch (text)
        {
            case ".":
                _completionSessionActive = true;
                ScheduleCompletionRefresh(immediate: true);
                break;
            case "(" or ",":
                ScheduleSignatureHelpRefresh(immediate: true);
                break;
            case ")":
                CloseSignatureHelp();
                break;
        }
    }

    private bool IsEscapedPosition(int offset)
    {
        if (offset <= 0)
            return false;

        var backslashes = 0;
        for (var index = offset - 1; index >= 0 && _editor.Document.GetCharAt(index) == '\\'; index--)
            backslashes++;

        return backslashes % 2 == 1;
    }

    private static bool ShouldCloseCompletionOnInput(string text)
    {
        if (text.Length != 1)
            return false;

        if (IsFilterCharacter(text[0]))
            return false;

        return char.GetUnicodeCategory(text[0]) switch
        {
            UnicodeCategory.UppercaseLetter => false,
            UnicodeCategory.LowercaseLetter => false,
            UnicodeCategory.TitlecaseLetter => false,
            UnicodeCategory.ModifierLetter => false,
            UnicodeCategory.OtherLetter => false,
            UnicodeCategory.LetterNumber => false,
            _ => true,
        };
    }

    private async Task ShowCompletionAsync(int? expectedRequestId = null, bool closeIfEmpty = false)
    {
        if (_editor.IsReadOnly)
            return;

        if (!IsMemberAccessCompletionContext() && !_completionSessionActive)
        {
            if (closeIfEmpty)
                CloseCompletion();
            return;
        }

        var requestId = expectedRequestId ?? Interlocked.Increment(ref _completionRequestId);
        var document = GetCurrentDocument();
        if (document == null)
            return;

        var position = _editor.CaretOffset;
        var filterPrefix = GetCompletionFilterPrefix();
        var memberAccess = IsMemberAccessCompletionContext();
        var snippetMatches = memberAccess
            ? []
            : CSharpScriptCodeSnippets.GetMatching(filterPrefix).ToList();
        var service = CompletionService.GetService(document);

        IReadOnlyList<CompletionItem> roslynItems = [];
        if (service != null)
        {
            try
            {
                var results = await Task.Run(async () =>
                        await service.GetCompletionsAsync(document, position).ConfigureAwait(false))
                    .ConfigureAwait(true);

                if (expectedRequestId.HasValue && expectedRequestId.Value != _completionRequestId)
                    return;

                roslynItems = results?.ItemsList ?? [];
            }
            catch
            {
                if (snippetMatches.Count == 0 && closeIfEmpty)
                    CloseCompletion();
                if (snippetMatches.Count == 0)
                    return;
            }
        }

        if (expectedRequestId.HasValue && expectedRequestId.Value != _completionRequestId)
            return;

        var orderedItems = OrderCompletionItems(roslynItems, filterPrefix);
        var entries = new List<CompletionListEntry>();
        foreach (var snippet in snippetMatches)
        {
            entries.Add(new CompletionListEntry
            {
                Snippet = snippet,
                DisplayText = $"▸ {snippet.Keyword}  {snippet.Description}",
            });
        }

        foreach (var item in orderedItems)
        {
            entries.Add(new CompletionListEntry
            {
                RoslynItem = item,
                DisplayText = FormatRoslynCompletionDisplay(item),
            });
        }

        if (entries.Count == 0)
        {
            if (closeIfEmpty)
                CloseCompletion();
            return;
        }

        var previousIndex = _completionPopup.IsOpen ? _completionList.SelectedIndex : 0;

        _completionSessionActive = true;
        _completionEntries.Clear();
        _completionEntries.AddRange(entries);
        _completionList.ItemsSource = _completionEntries.Select(entry => entry.DisplayText).ToList();
        if (_completionList.ItemCount > 0)
        {
            var selectedIndex = previousIndex < 0 ? 0 : Math.Min(previousIndex, _completionList.ItemCount - 1);
            _completionList.SelectedIndex = selectedIndex;
            _completionList.ScrollIntoView(selectedIndex);
        }

        PositionPopupAtCaret(_completionPopup, aboveCaret: false);
        _completionPopup.IsOpen = true;
    }

    private void PositionPopupAtCaret(Popup popup, bool aboveCaret)
    {
        _editor.TextArea.Caret.BringCaretToView();
        var caretPosition = _editor.TextArea.Caret.Position;
        var visualEdge = aboveCaret
            ? AvaloniaEdit.Rendering.VisualYPosition.LineTop
            : AvaloniaEdit.Rendering.VisualYPosition.LineBottom;
        var visualPos = _editor.TextArea.TextView.GetVisualPosition(caretPosition, visualEdge);
        popup.PlacementTarget = _editor.TextArea.TextView;
        popup.Placement = aboveCaret ? PlacementMode.Top : PlacementMode.Bottom;
        popup.PlacementRect = new Rect(visualPos.X, visualPos.Y, 1, 1);
    }

    private async void ApplySelectedCompletion()
    {
        if (!_completionPopup.IsOpen || _completionList.SelectedIndex < 0)
        {
            CloseCompletion();
            return;
        }

        var entry = _completionEntries[_completionList.SelectedIndex];
        if (entry.Snippet != null)
        {
            ApplySnippetCompletion(entry.Snippet);
            return;
        }

        if (entry.RoslynItem == null)
        {
            CloseCompletion();
            return;
        }

        var document = GetCurrentDocument();
        if (document == null)
        {
            CloseCompletion();
            return;
        }

        var item = entry.RoslynItem;
        var service = CompletionService.GetService(document);
        if (service == null)
        {
            CloseCompletion();
            return;
        }

        CompletionChange? change = null;
        try
        {
            change = await Task.Run(async () =>
                await service.GetChangeAsync(document, item).ConfigureAwait(false)).ConfigureAwait(true);
        }
        catch
        {
            CloseCompletion();
            return;
        }

        if (change == null)
        {
            CloseCompletion();
            return;
        }

        var textChange = change.TextChange;
        var replaceOffset = textChange.Span.Start;
        var replaceLength = textChange.Span.Length;
        var insertText = textChange.NewText ?? string.Empty;
        int caretOffset;
        if (IsMethodCompletionItem(item))
        {
            insertText = EnsureMethodHasEmptyArgumentList(insertText);
            caretOffset = GetCaretInsideEmptyArgumentList(replaceOffset, insertText);
        }
        else
        {
            caretOffset = change.NewPosition ?? replaceOffset + insertText.Length;
        }

        if (replaceOffset < 0
            || replaceLength < 0
            || replaceOffset + replaceLength > _editor.Document.TextLength)
        {
            CloseCompletion();
            return;
        }

        _updatingText = true;
        try
        {
            _editor.Document.Replace(replaceOffset, replaceLength, insertText);
            _editor.CaretOffset = Math.Clamp(caretOffset, 0, _editor.Document.TextLength);
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        CloseCompletion();
        SyncDocumentText();
        ScheduleDiagnostics(force: true);

        if (insertText.Contains('('))
            ScheduleSignatureHelpRefresh(immediate: true);
    }

    private void ApplySnippetCompletion(CodeSnippet snippet)
    {
        var filterPrefix = GetCompletionFilterPrefix();
        var replaceStart = _editor.CaretOffset - filterPrefix.Length;
        if (replaceStart < 0 || replaceStart + filterPrefix.Length > _editor.Document.TextLength)
        {
            CloseCompletion();
            return;
        }

        var line = _editor.Document.GetLineByOffset(replaceStart);
        var lineText = _editor.Document.GetText(line.Offset, line.Length);
        var baseIndent = GetLeadingWhitespace(lineText);
        var (text, caretInText, selectionLength) = CSharpScriptCodeSnippets.ExpandTemplate(
            snippet.Template,
            baseIndent);

        _updatingText = true;
        try
        {
            _editor.Document.Replace(replaceStart, filterPrefix.Length, text);
            var caretPosition = replaceStart + caretInText;
            _editor.CaretOffset = Math.Clamp(caretPosition, 0, _editor.Document.TextLength);
            if (selectionLength > 0)
                _editor.Select(caretPosition, selectionLength);
            _editor.TextArea.Caret.BringCaretToView();
        }
        finally
        {
            _updatingText = false;
        }

        CloseCompletion();
        SyncDocumentText();
        ScheduleDiagnostics(force: true);
    }

    private static string GetLeadingWhitespace(string lineText)
    {
        var length = 0;
        while (length < lineText.Length && (lineText[length] == ' ' || lineText[length] == '\t'))
            length++;

        return lineText[..length];
    }

    private static bool HasCompletionTag(CompletionItem item, string tag) =>
        item.Tags.Any(t => string.Equals(t, tag, StringComparison.Ordinal));

    private static bool IsMethodCompletionItem(CompletionItem item) =>
        HasCompletionTag(item, WellKnownTags.Method)
        || HasCompletionTag(item, WellKnownTags.ExtensionMethod);

    private static bool IsPropertyCompletionItem(CompletionItem item) =>
        HasCompletionTag(item, WellKnownTags.Property);

    private static bool IsFieldCompletionItem(CompletionItem item) =>
        HasCompletionTag(item, WellKnownTags.Field);

    private static string FormatRoslynCompletionDisplay(CompletionItem item)
    {
        var name = item.DisplayText ?? item.FilterText ?? string.Empty;
        if (IsMethodCompletionItem(item))
            return name.EndsWith("()", StringComparison.Ordinal) ? name : name + "()";

        if (IsPropertyCompletionItem(item))
            return "◆ " + name;

        if (IsFieldCompletionItem(item))
            return "▪ " + name;

        return name;
    }

    private static string EnsureMethodHasEmptyArgumentList(string insertText)
    {
        if (insertText.Contains('('))
            return insertText;

        return insertText + "()";
    }

    private static int GetCaretInsideEmptyArgumentList(int replaceOffset, string insertText)
    {
        var openIndex = insertText.IndexOf('(');
        return openIndex < 0
            ? replaceOffset + insertText.Length
            : replaceOffset + openIndex + 1;
    }
}
