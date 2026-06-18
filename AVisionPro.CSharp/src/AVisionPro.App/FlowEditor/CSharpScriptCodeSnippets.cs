using System.Text;
using Microsoft.CodeAnalysis.Completion;

namespace AVisionPro.App.FlowEditor;

internal sealed record CodeSnippet(string Keyword, string Description, string Template);

internal sealed class CompletionListEntry
{
    public CompletionItem? RoslynItem { get; init; }
    public CodeSnippet? Snippet { get; init; }
    public required string DisplayText { get; init; }
}

internal static class CSharpScriptCodeSnippets
{
    internal static readonly CodeSnippet[] All =
    [
        new(
            "for",
            "for 循环",
            """
            for (int i = 0; i < $length$; i++)
            {
                $0$
            }
            """.Trim()),
        new(
            "foreach",
            "foreach 循环",
            """
            foreach (var $item$ in $collection$)
            {
                $0$
            }
            """.Trim()),
        new(
            "if",
            "if 条件语句",
            """
            if ($condition$)
            {
                $0$
            }
            """.Trim()),
        new(
            "else",
            "else 分支",
            """
            else
            {
                $0$
            }
            """.Trim()),
        new(
            "while",
            "while 循环",
            """
            while ($condition$)
            {
                $0$
            }
            """.Trim()),
        new(
            "do",
            "do-while 循环",
            """
            do
            {
                $0$
            } while ($condition$);
            """.Trim()),
        new(
            "switch",
            "switch 分支",
            """
            switch ($expression$)
            {
                case $value$:
                    $0$
                    break;
                default:
                    break;
            }
            """.Trim()),
        new(
            "try",
            "try-catch 异常处理",
            """
            try
            {
                $0$
            }
            catch (Exception $ex$)
            {
                
            }
            """.Trim()),
        new(
            "using",
            "using 资源释放",
            """
            using ($resource$)
            {
                $0$
            }
            """.Trim()),
    ];

    internal static IEnumerable<CodeSnippet> GetMatching(string filterPrefix)
    {
        if (string.IsNullOrEmpty(filterPrefix))
            return All;

        return All.Where(snippet =>
            snippet.Keyword.StartsWith(filterPrefix, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool ShouldOfferCompletion(string filterPrefix) =>
        !string.IsNullOrEmpty(filterPrefix)
        && All.Any(snippet =>
            snippet.Keyword.StartsWith(filterPrefix, StringComparison.OrdinalIgnoreCase));

    internal static (string Text, int CaretOffset, int SelectionLength) ExpandTemplate(string template) =>
        ExpandTemplate(template, string.Empty);

    internal static (string Text, int CaretOffset, int SelectionLength) ExpandTemplate(
        string template,
        string baseIndent)
    {
        var result = new StringBuilder(template.Length);
        var caretOffset = -1;
        var selectionLength = 0;
        var outputPosition = 0;

        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] != '$')
            {
                result.Append(template[i]);
                outputPosition++;
                continue;
            }

            var end = template.IndexOf('$', i + 1);
            if (end < 0)
            {
                result.Append(template[i]);
                outputPosition++;
                continue;
            }

            var placeholder = template[(i + 1)..end];
            if (caretOffset < 0 && placeholder != "0")
            {
                caretOffset = outputPosition;
                selectionLength = placeholder.Length;
            }
            else if (caretOffset < 0 && placeholder == "0")
            {
                caretOffset = outputPosition;
                selectionLength = 0;
            }

            if (placeholder != "0")
            {
                result.Append(placeholder);
                outputPosition += placeholder.Length;
            }

            i = end;
        }

        var text = result.ToString().TrimEnd();
        if (caretOffset < 0)
            caretOffset = text.Length;

        return ApplyBaseIndent(text, caretOffset, selectionLength, baseIndent);
    }

    private static (string Text, int CaretOffset, int SelectionLength) ApplyBaseIndent(
        string text,
        int caretOffset,
        int selectionLength,
        string baseIndent)
    {
        if (string.IsNullOrEmpty(baseIndent))
            return (text, caretOffset, selectionLength);

        var lines = text.Split('\n');
        if (lines.Length <= 1)
            return (text, caretOffset, selectionLength);

        var caretLineIndex = caretOffset <= 0 ? 0 : text.AsSpan(0, Math.Min(caretOffset, text.Length)).Count('\n');
        var adjustedCaret = caretOffset + caretLineIndex * baseIndent.Length;

        var result = new StringBuilder(text.Length + lines.Length * baseIndent.Length);
        result.Append(lines[0]);
        for (var i = 1; i < lines.Length; i++)
        {
            result.Append('\n');
            result.Append(baseIndent);
            result.Append(lines[i]);
        }

        return (result.ToString(), adjustedCaret, selectionLength);
    }
}
