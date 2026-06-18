using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace AVisionPro.Scripting;

public sealed class FlowScriptProjectExportRequest
{
    public required string FlowId { get; init; }
    public required string NodeId { get; init; }
    public string? NodeTitle { get; init; }
    public required string SourceCode { get; init; }
    public required string ClassName { get; init; }
    public IReadOnlyList<FlowScriptReferenceItem> References { get; init; } = [];
    public IReadOnlyList<FlowScriptVariableItem> Inputs { get; init; } = [];
}

public sealed class FlowScriptProjectExportResult
{
    public bool Success { get; init; }
    public string? OutputDirectory { get; init; }
    public string? SolutionPath { get; init; }
    public string? ErrorMessage { get; init; }
}

public static class FlowScriptProjectExporter
{
    public static FlowScriptProjectExportResult Export(
        string parentDirectory,
        FlowScriptProjectExportRequest request)
    {
        if (string.IsNullOrWhiteSpace(parentDirectory))
        {
            return new FlowScriptProjectExportResult
            {
                Success = false,
                ErrorMessage = "导出目录无效",
            };
        }

        if (string.IsNullOrWhiteSpace(request.SourceCode))
        {
            return new FlowScriptProjectExportResult
            {
                Success = false,
                ErrorMessage = "脚本源码为空",
            };
        }

        var className = SanitizeProjectName(
            string.IsNullOrWhiteSpace(request.ClassName)
                ? FlowScriptConfig.DefaultClassName
                : request.ClassName);

        try
        {
            FlowScriptPaths.DeployContractAssembly();

            var outputDirectory = Path.Combine(
                parentDirectory,
                $"{className}_{SanitizeFileToken(request.NodeId)}");
            Directory.CreateDirectory(outputDirectory);

            var libsDirectory = Path.Combine(outputDirectory, "libs");
            Directory.CreateDirectory(libsDirectory);
            File.Copy(
                FlowScriptPaths.ContractAssemblyPath,
                Path.Combine(libsDirectory, "AVisionPro.Scripting.dll"),
                overwrite: true);

            var scriptProjectDir = Path.Combine(outputDirectory, className);
            var hostProjectDir = Path.Combine(outputDirectory, $"{className}.DebugHost");
            Directory.CreateDirectory(scriptProjectDir);
            Directory.CreateDirectory(hostProjectDir);
            Directory.CreateDirectory(Path.Combine(hostProjectDir, "Properties"));

            var sourceFileName = $"{className}.cs";
            File.WriteAllText(
                Path.Combine(scriptProjectDir, sourceFileName),
                request.SourceCode,
                Encoding.UTF8);

            var scriptProjectPath = Path.Combine(scriptProjectDir, $"{className}.csproj");
            File.WriteAllText(
                scriptProjectPath,
                BuildScriptProjectContent(className, request.References, libsDirectory),
                Encoding.UTF8);

            var hostProjectPath = Path.Combine(hostProjectDir, $"{className}.DebugHost.csproj");
            File.WriteAllText(
                hostProjectPath,
                BuildDebugHostProjectContent(className),
                Encoding.UTF8);

            File.WriteAllText(
                Path.Combine(hostProjectDir, "Program.cs"),
                BuildDebugHostProgramContent(className, request.Inputs),
                Encoding.UTF8);

            File.WriteAllText(
                Path.Combine(hostProjectDir, "Properties", "launchSettings.json"),
                BuildLaunchSettingsContent(className),
                Encoding.UTF8);

            var solutionPath = Path.Combine(outputDirectory, $"{className}.sln");
            File.WriteAllText(
                solutionPath,
                BuildSolutionContent(className, scriptProjectDir, hostProjectDir, outputDirectory),
                Encoding.UTF8);

            File.WriteAllText(
                Path.Combine(outputDirectory, "README.md"),
                BuildReadmeContent(className, request, solutionPath),
                Encoding.UTF8);

            return new FlowScriptProjectExportResult
            {
                Success = true,
                OutputDirectory = outputDirectory,
                SolutionPath = solutionPath,
            };
        }
        catch (Exception ex)
        {
            return new FlowScriptProjectExportResult
            {
                Success = false,
                ErrorMessage = ex.Message,
            };
        }
    }

    public static FlowScriptProjectExportRequest CreateRequest(
        JsonObject config,
        string flowId,
        string nodeId,
        string? nodeTitle = null) =>
        new()
        {
            FlowId = flowId,
            NodeId = nodeId,
            NodeTitle = nodeTitle,
            SourceCode = FlowScriptConfig.GetScriptSource(config),
            ClassName = FlowScriptConfig.GetScriptClassName(config),
            References = FlowScriptConfig.GetReferences(config),
            Inputs = FlowScriptConfig.GetInputs(config),
        };

    private static string BuildScriptProjectContent(
        string className,
        IReadOnlyList<FlowScriptReferenceItem> references,
        string libsDirectory)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<Project Sdk=\"Microsoft.NET.Sdk\">");
        builder.AppendLine("  <PropertyGroup>");
        builder.AppendLine("    <TargetFramework>net8.0</TargetFramework>");
        builder.AppendLine("    <ImplicitUsings>enable</ImplicitUsings>");
        builder.AppendLine("    <Nullable>enable</Nullable>");
        builder.AppendLine($"    <AssemblyName>{className}</AssemblyName>");
        builder.AppendLine("    <DebugType>portable</DebugType>");
        builder.AppendLine("  </PropertyGroup>");
        builder.AppendLine("  <ItemGroup>");
        builder.AppendLine("    <Reference Include=\"AVisionPro.Scripting\">");
        builder.AppendLine($"      <HintPath>{ToMsBuildPath(Path.Combine("..", "libs", "AVisionPro.Scripting.dll"))}</HintPath>");
        builder.AppendLine("    </Reference>");

        foreach (var reference in references)
        {
            if (string.IsNullOrWhiteSpace(reference.Path) || !File.Exists(reference.Path))
                continue;

            var name = SanitizeReferenceName(reference);
            builder.AppendLine($"    <Reference Include=\"{name}\">");
            builder.AppendLine($"      <HintPath>{XmlEscape(Path.GetFullPath(reference.Path))}</HintPath>");
            builder.AppendLine("    </Reference>");
        }

        builder.AppendLine("  </ItemGroup>");
        builder.AppendLine("</Project>");
        return builder.ToString();
    }

    private static string BuildDebugHostProjectContent(string className)
    {
        return $$"""
                 <Project Sdk="Microsoft.NET.Sdk">
                   <PropertyGroup>
                     <OutputType>Exe</OutputType>
                     <TargetFramework>net8.0</TargetFramework>
                     <ImplicitUsings>enable</ImplicitUsings>
                     <Nullable>enable</Nullable>
                     <RootNamespace>{{className}}.DebugHost</RootNamespace>
                     <AssemblyName>{{className}}.DebugHost</AssemblyName>
                   </PropertyGroup>
                   <ItemGroup>
                     <ProjectReference Include="..\{{className}}\{{className}}.csproj" />
                     <Reference Include="AVisionPro.Scripting">
                       <HintPath>..\libs\AVisionPro.Scripting.dll</HintPath>
                     </Reference>
                   </ItemGroup>
                 </Project>
                 """;
    }

    private static string BuildDebugHostProgramContent(
        string className,
        IReadOnlyList<FlowScriptVariableItem> inputs)
    {
        var builder = new StringBuilder();
        builder.AppendLine("using AVisionPro.Scripting;");
        builder.AppendLine();
        builder.AppendLine("var inputs = new Dictionary<string, string>(StringComparer.Ordinal)");
        builder.AppendLine("{");

        if (inputs.Count == 0)
        {
            builder.AppendLine("};");
        }
        else
        {
            for (var i = 0; i < inputs.Count; i++)
            {
                var input = inputs[i];
                var value = DefaultDebugInputValue(input.ValueType);
                var comma = i < inputs.Count - 1 ? "," : string.Empty;
                builder.AppendLine($"    [\"{EscapeCSharpString(input.Name)}\"] = \"{EscapeCSharpString(value)}\"{comma}");
            }

            builder.AppendLine("};");
        }

        builder.AppendLine();
        builder.AppendLine("var context = new FlowScriptRuntimeContext(inputs);");
        builder.AppendLine($"var script = new {className}();");
        builder.AppendLine("script.Run(context);");
        builder.AppendLine();
        builder.AppendLine("Console.WriteLine(\"脚本执行完成。输出:\");");
        builder.AppendLine("foreach (var (key, value) in context.Outputs)");
        builder.AppendLine("    Console.WriteLine($\"  {key} = {value}\");");
        return builder.ToString();
    }

    private static string BuildLaunchSettingsContent(string className) =>
        $$"""
          {
            "profiles": {
              "{{className}}.DebugHost": {
                "commandName": "Project"
              }
            }
          }
          """;

    private static string BuildSolutionContent(
        string className,
        string scriptProjectDir,
        string hostProjectDir,
        string outputDirectory)
    {
        var scriptProjectGuid = CreateProjectGuid($"{className}.csproj");
        var hostProjectGuid = CreateProjectGuid($"{className}.DebugHost.csproj");
        var scriptRelative = ToSlnRelativePath(outputDirectory, scriptProjectDir, $"{className}.csproj");
        var hostRelative = ToSlnRelativePath(outputDirectory, hostProjectDir, $"{className}.DebugHost.csproj");

        return $$"""
                 Microsoft Visual Studio Solution File, Format Version 12.00
                 # Visual Studio Version 17
                 VisualStudioVersion = 17.0.31903.59
                 MinimumVisualStudioVersion = 10.0.40219.1
                 Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "{{className}}", "{{scriptRelative}}", "{{scriptProjectGuid}}"
                 EndProject
                 Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "{{className}}.DebugHost", "{{hostRelative}}", "{{hostProjectGuid}}"
                 EndProject
                 Global
                 	GlobalSection(SolutionConfigurationPlatforms) = preSolution
                 		Debug|Any CPU = Debug|Any CPU
                 		Release|Any CPU = Release|Any CPU
                 	EndGlobalSection
                 	GlobalSection(ProjectConfigurationPlatforms) = postSolution
                 		{{scriptProjectGuid}}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
                 		{{scriptProjectGuid}}.Debug|Any CPU.Build.0 = Debug|Any CPU
                 		{{scriptProjectGuid}}.Release|Any CPU.ActiveCfg = Release|Any CPU
                 		{{scriptProjectGuid}}.Release|Any CPU.Build.0 = Release|Any CPU
                 		{{hostProjectGuid}}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
                 		{{hostProjectGuid}}.Debug|Any CPU.Build.0 = Debug|Any CPU
                 		{{hostProjectGuid}}.Release|Any CPU.ActiveCfg = Release|Any CPU
                 		{{hostProjectGuid}}.Release|Any CPU.Build.0 = Release|Any CPU
                 	EndGlobalSection
                 	GlobalSection(SolutionProperties) = preSolution
                 		HideSolutionNode = FALSE
                 	EndGlobalSection
                 EndGlobal
                 """;
    }

    private static string BuildReadmeContent(
        string className,
        FlowScriptProjectExportRequest request,
        string solutionPath)
    {
        var title = string.IsNullOrWhiteSpace(request.NodeTitle)
            ? className
            : request.NodeTitle.Trim();

        return $$"""
                 # {{title}} · 脚本调试工程

                 由 AVisionPro 流程编辑器导出，可在 Visual Studio / Rider 中编辑、编译与断点调试。

                 ## 打开工程

                 1. 双击 `{{Path.GetFileName(solutionPath)}}` 打开解决方案。
                 2. 将 **`{{className}}.DebugHost`** 设为启动项目。

                 ## 本地调试（推荐）

                 1. 在 `{{className}}/{{className}}.cs` 中设置断点。
                 2. 按 **F5** 运行 DebugHost；测试输入在 `{{className}}.DebugHost/Program.cs` 中修改。
                 3. 控制台会打印脚本输出变量。

                 ## 附加到 AVisionPro 主程序

                 1. 在本工程中编译 **Debug** 配置，生成带 PDB 的 DLL。
                 2. 将编译结果复制到 AVisionPro 脚本缓存目录，或在主程序节点设置中重新编译同步。
                 3. 启动 AVisionPro，在 VS/Rider 中选择 **附加到进程**，附加到 `AVisionPro.App`。
                 4. 在流程编辑器中单节点运行该脚本，断点会在附加调试器中命中。

                 ## 目录说明

                 - `{{className}}/` — 脚本类库（与流程节点源码一致）
                 - `{{className}}.DebugHost/` — 本地调试启动项目
                 - `libs/AVisionPro.Scripting.dll` — 脚本 API 契约程序集

                 ## 元数据

                 - 流程 ID: `{{request.FlowId}}`
                 - 节点 ID: `{{request.NodeId}}`
                 - 导出时间: {{DateTime.Now:yyyy-MM-dd HH:mm:ss}}
                 """;
    }

    private static string DefaultDebugInputValue(ScriptPortValueType type) => type switch
    {
        ScriptPortValueType.Bool => "false",
        ScriptPortValueType.Char => "\0",
        ScriptPortValueType.String => string.Empty,
        _ when ScriptPortValueTypeNames.IsInteger(type) => "0",
        _ when ScriptPortValueTypeNames.IsFloatingPoint(type) => "0",
        _ => string.Empty,
    };

    private static string SanitizeProjectName(string name)
    {
        var trimmed = name.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return FlowScriptConfig.DefaultClassName;

        var builder = new StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
        {
            if (char.IsLetterOrDigit(ch) || ch == '_')
                builder.Append(ch);
            else if (builder.Length > 0 && builder[^1] != '_')
                builder.Append('_');
        }

        var result = builder.ToString().Trim('_');
        if (string.IsNullOrEmpty(result))
            return FlowScriptConfig.DefaultClassName;

        if (char.IsDigit(result[0]))
            result = "Script_" + result;

        return result;
    }

    private static string SanitizeFileToken(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (char.IsLetterOrDigit(ch) || ch is '_' or '-')
                builder.Append(ch);
        }

        var result = builder.ToString();
        return string.IsNullOrEmpty(result) ? "node" : result;
    }

    private static string SanitizeReferenceName(FlowScriptReferenceItem reference)
    {
        if (!string.IsNullOrWhiteSpace(reference.Name))
            return SanitizeProjectName(reference.Name);

        return Path.GetFileNameWithoutExtension(reference.Path);
    }

    private static string CreateProjectGuid(string seed)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(seed));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash).ToString("B").ToUpperInvariant();
    }

    private static string ToSlnRelativePath(string root, string projectDir, string fileName) =>
        Path.GetRelativePath(root, Path.Combine(projectDir, fileName))
            .Replace(Path.DirectorySeparatorChar, '\\');

    private static string ToMsBuildPath(string path) =>
        path.Replace(Path.DirectorySeparatorChar, '\\');

    private static string XmlEscape(string value) =>
        value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string EscapeCSharpString(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
}
