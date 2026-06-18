namespace AVisionPro.Scripting;

public sealed class FlowScriptBuiltInReferenceItem
{
    public string Category { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
}

/// <summary>脚本编译与编辑器始终包含的内置引用（系统库 + 脚本契约）。</summary>
public static class FlowScriptBuiltInReferences
{
    public static IReadOnlyList<FlowScriptBuiltInReferenceItem> GetAll()
    {
        FlowScriptPaths.DeployContractAssembly();

        var items = new List<FlowScriptBuiltInReferenceItem>
        {
            new()
            {
                Category = "脚本 API",
                Name = "AVisionPro.Scripting",
                Path = FlowScriptPaths.ContractAssemblyPath,
                Description = "IFlowScript / IFlowScriptContext（脚本父接口）",
            },
        };

        AddSystemAssembly(items, typeof(object), "基础类型（Object、String、数值等）");
        AddSystemAssembly(items, typeof(System.Linq.Enumerable), "LINQ 扩展方法");
        AddSystemAssembly(items, typeof(System.Collections.Generic.List<>), "泛型集合");
        AddSystemAssembly(items, typeof(System.Threading.Tasks.Task), "Task / async-await");

        return items;
    }

    private static void AddSystemAssembly(
        ICollection<FlowScriptBuiltInReferenceItem> items,
        Type anchorType,
        string description)
    {
        var path = anchorType.Assembly.Location;
        if (string.IsNullOrWhiteSpace(path))
            return;

        items.Add(new FlowScriptBuiltInReferenceItem
        {
            Category = "系统",
            Name = anchorType.Assembly.GetName().Name ?? Path.GetFileNameWithoutExtension(path),
            Path = path,
            Description = description,
        });
    }
}
