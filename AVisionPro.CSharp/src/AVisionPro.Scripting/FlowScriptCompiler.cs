using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace AVisionPro.Scripting;

public sealed class FlowScriptCompileResult
{
    public bool Success { get; init; }
    public string? OutputPath { get; init; }
    public string? RelativePath { get; init; }
    public int Version { get; init; }
    public string? ErrorText { get; init; }
}

public static class FlowScriptCompiler
{
    public static FlowScriptCompileResult Compile(
        string flowId,
        string nodeId,
        int nextVersion,
        string sourceCode,
        string assemblyName,
        IEnumerable<string> userReferencePaths)
    {
        if (string.IsNullOrWhiteSpace(sourceCode))
        {
            return new FlowScriptCompileResult
            {
                Success = false,
                ErrorText = "脚本源码为空",
            };
        }

        var references = FlowScriptReferenceResolver.BuildReferences(userReferencePaths);
        var syntaxTree = CSharpSyntaxTree.ParseText(
            sourceCode,
            new CSharpParseOptions(LanguageVersion.Latest));

        var compilation = CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                allowUnsafe: false));

        var relativePath = FlowScriptPaths.BuildRelativeDllPath(flowId, nodeId, nextVersion);
        var outputDir = FlowScriptPaths.BuildDllDirectory(flowId, nodeId);
        Directory.CreateDirectory(outputDir);
        var outputPath = FlowScriptPaths.ResolveDllPath(relativePath);

        using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var emitResult = compilation.Emit(stream);
        if (emitResult.Success)
        {
            return new FlowScriptCompileResult
            {
                Success = true,
                OutputPath = outputPath,
                RelativePath = relativePath,
                Version = nextVersion,
            };
        }

        var errors = emitResult.Diagnostics
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString());
        return new FlowScriptCompileResult
        {
            Success = false,
            ErrorText = string.Join(Environment.NewLine, errors),
        };
    }
}
