using System.Text.Json;
using System.Text.Json.Serialization;
using AVisionPro.Core.Settings;

namespace AVisionPro.Core.Flow;

public sealed class FlowGraph
{
    [JsonPropertyName("nodes")]
    public List<FlowGraphNode> Nodes { get; set; } = [];

    [JsonPropertyName("connections")]
    public List<FlowGraphConnection> Connections { get; set; } = [];

    public static FlowGraph? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        return QtJsonCompat.Deserialize<FlowGraph>(json, JsonOptions);
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static FlowGraph CreateEmpty() => new();

    public FlowGraph Clone()
    {
        var json = ToJson();
        return Parse(json) ?? new FlowGraph();
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = false,
    };
}

public sealed class FlowGraphNode
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public int Type { get; set; }

    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }

    [JsonPropertyName("config")]
    public JsonElement Config { get; set; }

    public FlowNodeType NodeType => Enum.IsDefined(typeof(FlowNodeType), Type)
        ? (FlowNodeType)Type
        : FlowNodeType.Start;
}

public sealed class FlowGraphConnection
{
    [JsonPropertyName("from")]
    public string From { get; set; } = string.Empty;

    [JsonPropertyName("to")]
    public string To { get; set; } = string.Empty;

    [JsonPropertyName("branchIndex")]
    public int BranchIndex { get; set; } = -1;
}
