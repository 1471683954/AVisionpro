using Microsoft.CodeAnalysis;

namespace AVisionPro.Scripting;

public static class FlowScriptReferenceResolver
{
    private static IReadOnlyList<MetadataReference>? _editorReferenceCache;
    private static string _editorReferenceCacheKey = string.Empty;
    private static readonly object EditorReferenceLock = new();

    public static IReadOnlyList<MetadataReference> BuildReferences(IEnumerable<string> userDllPaths)
    {
        FlowScriptPaths.DeployContractAssembly();

        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddReference(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;
            var full = Path.GetFullPath(path);
            if (!seen.Add(full))
                return;
            refs.Add(MetadataReference.CreateFromFile(full));
        }

        var trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (trustedAssemblies != null)
        {
            foreach (var path in trustedAssemblies)
                AddReference(path);
        }
        else
        {
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrEmpty(runtimeDir))
            {
                foreach (var file in Directory.EnumerateFiles(runtimeDir, "*.dll"))
                    AddReference(file);
            }
        }

        AddReference(FlowScriptPaths.ContractAssemblyPath);

        foreach (var path in userDllPaths)
            AddReference(path);

        return refs;
    }

    /// <summary>编辑器 IntelliSense 用精简引用集，避免加载全部 BCL 导致补全缓慢。</summary>
    public static IReadOnlyList<MetadataReference> BuildEditorReferences(IEnumerable<string> userDllPaths)
    {
        FlowScriptPaths.DeployContractAssembly();

        var userKey = string.Join('|', userDllPaths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(Path.GetFullPath)
            .Order(StringComparer.OrdinalIgnoreCase));
        var cacheKey = $"{userKey}|{FlowScriptPaths.ContractAssemblyPath}";

        lock (EditorReferenceLock)
        {
            if (_editorReferenceCache != null && cacheKey == _editorReferenceCacheKey)
                return _editorReferenceCache;
        }

        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddReference(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return;
            var full = Path.GetFullPath(path);
            if (!seen.Add(full))
                return;
            refs.Add(MetadataReference.CreateFromFile(full));
        }

        void AddAssembly(Type anchorType)
        {
            var location = anchorType.Assembly.Location;
            if (!string.IsNullOrEmpty(location))
                AddReference(location);
        }

        AddAssembly(typeof(object));
        AddAssembly(typeof(System.Linq.Enumerable));
        AddAssembly(typeof(System.Collections.Generic.List<>));
        AddReference(FlowScriptPaths.ContractAssemblyPath);

        foreach (var path in userDllPaths)
            AddReference(path);

        lock (EditorReferenceLock)
        {
            _editorReferenceCache = refs;
            _editorReferenceCacheKey = cacheKey;
        }

        return refs;
    }
}
