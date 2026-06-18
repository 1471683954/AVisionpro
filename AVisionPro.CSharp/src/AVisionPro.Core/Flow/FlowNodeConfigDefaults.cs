using System.Text.Json;
using System.Text.Json.Nodes;
using AVisionPro.Core.Utilities;

namespace AVisionPro.Core.Flow;

public static class FlowNodeConfigDefaults
{
    public static JsonElement CreateDefaultConfig(FlowNodeType type)
    {
        var node = CreateDefaultConfigNode(type);
        node["enabled"] = true;
        return JsonSerializer.SerializeToElement(node);
    }

    private static JsonObject CreateDefaultConfigNode(FlowNodeType type)
    {
        var config = new JsonObject();
        switch (type)
        {
            case FlowNodeType.ReadPlc:
                config["readPlcItems"] = new JsonArray();
                break;
            case FlowNodeType.ReadImage:
                config["varName"] = "image";
                break;
            case FlowNodeType.VisionProcess:
                config["serverId"] = string.Empty;
                break;
            case FlowNodeType.WritePlc:
                config["variableId"] = string.Empty;
                config["value"] = "1";
                break;
            case FlowNodeType.Branch:
            {
                var branches = new JsonArray
                {
                    DefaultBranchEntry("分支1"),
                    DefaultBranchEntry("分支2"),
                };
                config["branches"] = branches;
                break;
            }
            case FlowNodeType.Delay:
                config["delayMs"] = 500;
                break;
            case FlowNodeType.DisplayView:
                config["sourceNodeId"] = string.Empty;
                config["boolSourceNodeId"] = string.Empty;
                config["windowIndex"] = 0;
                break;
            case FlowNodeType.ReadVisionVar:
                config["serverId"] = string.Empty;
                config["varName"] = string.Empty;
                config["valueType"] = string.Empty;
                break;
            case FlowNodeType.WriteVisionVar:
                config["serverId"] = string.Empty;
                config["varName"] = string.Empty;
                config["value"] = string.Empty;
                config["valueType"] = string.Empty;
                break;
            case FlowNodeType.ConvertAngle:
                config["angle"] = 0.0;
                config["sourceNodeId"] = string.Empty;
                config["serialPortId"] = string.Empty;
                config["speed"] = 100.0;
                break;
            case FlowNodeType.HomeAngle:
                config["angle"] = 0.0;
                config["sourceNodeId"] = string.Empty;
                config["serialPortId"] = string.Empty;
                config["speed"] = 100.0;
                break;
            case FlowNodeType.SaveImage:
                config["sourceNodeId"] = string.Empty;
                config["saveFolder"] = string.Empty;
                config["pathSegments"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "time",
                        ["format"] = "yyyyMMdd_HHmmss",
                    },
                    new JsonObject
                    {
                        ["type"] = "fixed",
                        ["value"] = ".png",
                    },
                };
                break;
            case FlowNodeType.CSharpScript:
                config["scriptInputs"] = new JsonArray();
                config["scriptOutputs"] = new JsonArray();
                config["references"] = new JsonArray();
                config["dllVersion"] = 0;
                break;
        }

        return config;
    }

    private static JsonObject DefaultBranchEntry(string name) => CreateBranchEntry(name);

    public static JsonObject CreateBranchEntry(string name) => new()
    {
        ["name"] = name,
        ["sourceNodeId"] = string.Empty,
        ["operator"] = "==",
        ["compareValue"] = "1",
        ["flowId"] = string.Empty,
    };

    public static bool IsMatReadVisionVarConfig(JsonElement config)
    {
        if (config.ValueKind != JsonValueKind.Object)
            return false;
        if (!config.TryGetProperty("valueType", out var valueType))
            return false;
        return VisionVariableFetcher.IsMatLikeType(valueType.GetString());
    }

    public static bool IsModuleEnabled(JsonElement config)
    {
        if (config.ValueKind != JsonValueKind.Object)
            return true;
        if (config.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False)
            return false;
        return true;
    }

    public static JsonElement WithModuleEnabled(JsonElement config, bool enabled)
    {
        JsonObject obj = config.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(config.GetRawText())!.AsObject()
            : new JsonObject();
        obj["enabled"] = enabled;
        return JsonSerializer.SerializeToElement(obj);
    }
}
