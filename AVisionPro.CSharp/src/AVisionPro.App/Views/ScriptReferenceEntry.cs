using AVisionPro.Scripting;

namespace AVisionPro.App.Views;

public sealed class ScriptReferenceEntry
{
    public string Category { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }

    public string StatusText
    {
        get
        {
            if (IsBuiltIn)
                return File.Exists(Path) ? "内置" : "缺失";

            return File.Exists(Path) ? "正常" : "缺失";
        }
    }

    public static ScriptReferenceEntry FromBuiltIn(FlowScriptBuiltInReferenceItem item) => new()
    {
        Category = item.Category,
        Name = item.Name,
        Path = item.Path,
        Description = item.Description,
        IsBuiltIn = true,
    };

    public static ScriptReferenceEntry FromUser(FlowScriptReferenceItem item) => new()
    {
        Category = "附加",
        Name = item.Name,
        Path = item.Path,
        Description = string.Empty,
        IsBuiltIn = false,
    };
}
