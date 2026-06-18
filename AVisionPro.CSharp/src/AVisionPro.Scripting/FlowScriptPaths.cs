namespace AVisionPro.Scripting;

public static class FlowScriptPaths
{
    public static string AppDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AVisionPro");

    public static string ScriptingContractDirectory =>
        Path.Combine(AppDataRoot, "scripting");

    public static string ContractAssemblyPath =>
        Path.Combine(ScriptingContractDirectory, "AVisionPro.Scripting.dll");

    public static string ScriptCacheRoot =>
        Path.Combine(AppDataRoot, "script-cache");

    public static string ResolveDllPath(string relativePath) =>
        Path.Combine(ScriptCacheRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public static string BuildRelativeDllPath(string flowId, string nodeId, int version) =>
        $"{flowId}/{nodeId}/v{version}.dll";

    public static string BuildDllDirectory(string flowId, string nodeId) =>
        Path.Combine(ScriptCacheRoot, flowId, nodeId);

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(ScriptingContractDirectory);
        Directory.CreateDirectory(ScriptCacheRoot);
    }

    public static void DeployContractAssembly()
    {
        EnsureDirectories();
        var source = Path.Combine(AppContext.BaseDirectory, "AVisionPro.Scripting.dll");
        if (!File.Exists(source))
            return;

        var target = ContractAssemblyPath;
        if (!File.Exists(target) || File.GetLastWriteTimeUtc(source) > File.GetLastWriteTimeUtc(target))
            File.Copy(source, target, overwrite: true);
    }
}
