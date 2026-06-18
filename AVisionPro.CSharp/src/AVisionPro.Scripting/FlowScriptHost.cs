using System.Reflection;
using System.Runtime.Loader;

namespace AVisionPro.Scripting;

public sealed class FlowScriptRunResult
{
    public bool Success { get; init; }
    public IReadOnlyDictionary<string, string>? Outputs { get; init; }
    public string? ErrorMessage { get; init; }
}

public static class FlowScriptHost
{
    public static FlowScriptRunResult Run(
        string dllPath,
        string? className,
        IReadOnlyDictionary<string, string> inputs)
    {
        if (!File.Exists(dllPath))
        {
            return new FlowScriptRunResult
            {
                Success = false,
                ErrorMessage = $"脚本 DLL 不存在: {dllPath}",
            };
        }

        try
        {
            var context = new FlowScriptRuntimeContext(inputs);
            var loadContext = new ScriptAssemblyLoadContext(dllPath);
            var assembly = loadContext.LoadFromAssemblyPath(Path.GetFullPath(dllPath));
            var scriptType = ResolveScriptType(assembly, className);
            if (scriptType == null)
            {
                return new FlowScriptRunResult
                {
                    Success = false,
                    ErrorMessage = string.IsNullOrWhiteSpace(className)
                        ? "未找到实现 IFlowScript 的类型"
                        : $"未找到脚本类型: {className}",
                };
            }

            if (Activator.CreateInstance(scriptType) is not IFlowScript script)
            {
                return new FlowScriptRunResult
                {
                    Success = false,
                    ErrorMessage = $"无法创建脚本实例: {scriptType.FullName}",
                };
            }

            script.Run(context);
            return new FlowScriptRunResult
            {
                Success = true,
                Outputs = new Dictionary<string, string>(context.Outputs, StringComparer.Ordinal),
            };
        }
        catch (Exception ex)
        {
            return new FlowScriptRunResult
            {
                Success = false,
                ErrorMessage = ex.Message,
            };
        }
    }

    private static Type? ResolveScriptType(Assembly assembly, string? className)
    {
        if (!string.IsNullOrWhiteSpace(className))
        {
            var named = assembly.GetType(className, throwOnError: false, ignoreCase: false)
                ?? assembly.GetTypes().FirstOrDefault(t => t.Name == className);
            if (named != null && typeof(IFlowScript).IsAssignableFrom(named))
                return named;
            return null;
        }

        return assembly.GetTypes()
            .FirstOrDefault(t => typeof(IFlowScript).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false });
    }

    private sealed class ScriptAssemblyLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public ScriptAssemblyLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path != null ? LoadFromAssemblyPath(path) : null;
        }
    }
}
