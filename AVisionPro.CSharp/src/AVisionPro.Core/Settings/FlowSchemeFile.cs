using System.Text.Json;
using System.Text.Json.Serialization;
using AVisionPro.Core.Flow;

namespace AVisionPro.Core.Settings;

/// <summary>流程方案文件（.avflow），格式与 Qt FlowStore flows 数组兼容。</summary>
public static class FlowSchemeFile
{
    public const string Extension = ".avflow";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static IReadOnlyList<FlowSchemeFlow> Load(string filePath)
    {
        var json = File.ReadAllText(filePath);
        return ParseJson(json);
    }

    public static IReadOnlyList<FlowSchemeFlow> ParseJson(string json)
    {
        var entries = QtJsonCompat.Deserialize<List<FlowSchemeEntry>>(json, JsonOptions);
        if (entries == null || entries.Count == 0)
            return [];

        var flows = new List<FlowSchemeFlow>();
        foreach (var entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name))
                continue;

            var graph = string.IsNullOrWhiteSpace(entry.Data)
                ? FlowGraph.CreateEmpty()
                : FlowGraph.Parse(entry.Data) ?? FlowGraph.CreateEmpty();

            flows.Add(new FlowSchemeFlow
            {
                Id = entry.Id,
                Name = entry.Name,
                Graph = graph,
            });
        }

        return flows;
    }

    public static string Serialize(IReadOnlyList<FlowStore.FlowStoreItem> flows)
    {
        var entries = flows
            .Where(flow => !string.IsNullOrWhiteSpace(flow.Id) && !string.IsNullOrWhiteSpace(flow.Name))
            .Select(flow => new FlowSchemeEntry
            {
                Id = flow.Id,
                Name = flow.Name,
                Data = flow.DataJson ?? string.Empty,
            })
            .ToList();

        return JsonSerializer.Serialize(entries, JsonOptions);
    }

    public static void Save(string filePath, IReadOnlyList<FlowStore.FlowStoreItem> flows)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        File.WriteAllText(filePath, Serialize(flows));
    }

    public static IReadOnlyList<FlowStore.FlowStoreItem> ReadStoreItems()
    {
        return FlowStore.LoadFlows()
            .Select(meta => new FlowStore.FlowStoreItem
            {
                Id = meta.Id,
                Name = meta.Name,
                DataJson = FlowStore.LoadFlowDataJson(meta.Id) ?? string.Empty,
            })
            .ToList();
    }

    public static string? SerializeFromStore()
    {
        var items = ReadStoreItems();
        if (items.Count == 0)
            return null;

        return Serialize(items);
    }

    public static void ApplyToStore(IReadOnlyList<FlowSchemeFlow> flows)
    {
        var items = flows
            .Select(flow => new FlowStore.FlowStoreItem
            {
                Id = flow.Id,
                Name = flow.Name,
                DataJson = flow.Graph.ToJson(),
            })
            .ToList();

        FlowStore.SaveFlows(items);
    }

    private sealed class FlowSchemeEntry
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("data")]
        public string? Data { get; set; }
    }
}

public sealed class FlowSchemeFlow
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required FlowGraph Graph { get; init; }
}
