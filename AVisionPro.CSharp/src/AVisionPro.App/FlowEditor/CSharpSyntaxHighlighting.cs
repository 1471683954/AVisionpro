using System.Xml;
using Avalonia.Platform;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AVisionPro.App.FlowEditor;

internal static class CSharpSyntaxHighlighting
{
    private static IHighlightingDefinition? _definition;
    private static readonly object Sync = new();

    internal static IHighlightingDefinition? Create()
    {
        if (_definition != null)
            return _definition;

        lock (Sync)
        {
            if (_definition != null)
                return _definition;

            using var stream = AssetLoader.Open(new Uri("avares://AVisionPro.App/Assets/Editor/CSharpAvp.xshd"));
            using var reader = XmlReader.Create(stream);
            _definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
            return _definition;
        }
    }
}
