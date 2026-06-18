using System.Text.Json.Nodes;
using AVisionPro.Scripting;

FlowScriptPaths.DeployContractAssembly();

const string flowId = "integration-flow";
const string nodeId = "integration-node";

var config = new JsonObject();
FlowScriptConfig.EnsureDefaults(config);
FlowScriptConfig.SetInputs(config,
[
    new FlowScriptVariableItem { Key = "输入1", Name = "delay", ValueType = ScriptPortValueType.Int32 },
]);
FlowScriptConfig.SetOutputs(config,
[
    new FlowScriptVariableItem
    {
        Key = "输出1",
        Name = "result",
        SourceKey = "out_1",
        ValueType = ScriptPortValueType.String,
    },
]);

config[FlowScriptConfig.ScriptSourceKey] =
    """
    using AVisionPro.Scripting;

    public sealed class ScriptModule : IFlowScript
    {
        public void Run(IFlowScriptContext ctx)
        {
            ctx.SetOutput("out_1", ctx.GetInput<int>("delay").ToString());
        }
    }
    """;

var compile1 = FlowScriptConfig.CompileNode(config, flowId, nodeId);
if (!compile1.Success)
{
    Console.Error.WriteLine($"Compile v1 failed: {compile1.ErrorText}");
    return 1;
}

Console.WriteLine($"Compile v1 OK -> {compile1.RelativePath}");

var run1 = FlowScriptHost.Run(compile1.OutputPath!, "ScriptModule", new Dictionary<string, string>
{
    ["delay"] = "42",
});
if (!run1.Success || run1.Outputs?["out_1"] != "42")
{
    Console.Error.WriteLine($"Run v1 failed: {run1.ErrorMessage} value={run1.Outputs?.GetValueOrDefault("out_1")}");
    return 1;
}

Console.WriteLine("Run v1 OK -> out_1=42");

config[FlowScriptConfig.ScriptSourceKey] =
    """
    using AVisionPro.Scripting;

    public sealed class ScriptModule : IFlowScript
    {
        public void Run(IFlowScriptContext ctx)
        {
            ctx.SetOutput("out_1", (ctx.GetInput<int>("delay") * 2).ToString());
        }
    }
    """;

var compile2 = FlowScriptConfig.CompileNode(config, flowId, nodeId);
if (!compile2.Success || compile2.Version != compile1.Version + 1)
{
    Console.Error.WriteLine($"Compile v2 failed or version not incremented: v{compile2.Version}");
    return 1;
}

Console.WriteLine($"Compile v2 OK -> v{compile2.Version}");

var run2 = FlowScriptHost.Run(compile2.OutputPath!, "ScriptModule", new Dictionary<string, string>
{
    ["delay"] = "42",
});
if (!run2.Success || run2.Outputs?["out_1"] != "84")
{
    Console.Error.WriteLine($"Run v2 failed: {run2.ErrorMessage} value={run2.Outputs?.GetValueOrDefault("out_1")}");
    return 1;
}

Console.WriteLine("Run v2 OK -> out_1=84");
Console.WriteLine("FlowScript integration test passed.");
return 0;
