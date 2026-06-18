using System.Text.Json;
using AVisionPro.Core.Flow;

namespace AVisionPro.Core.Settings;

public static class FlowStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static IReadOnlyList<FlowMeta> LoadFlows()
    {
        var settings = new QtIniSettings();
        if (!settings.Exists)
            return [];

        settings.Reload();
        var flowsJson = settings.GetValue("FlowEditor", "flows");
        if (!string.IsNullOrWhiteSpace(flowsJson))
        {
            try
            {
                var entries = QtJsonCompat.Deserialize<List<FlowStoreEntry>>(flowsJson, JsonOptions);
                if (entries == null)
                    return [];

                return entries
                    .Where(e => !string.IsNullOrEmpty(e.Id) && !string.IsNullOrEmpty(e.Name))
                    .Select(e => new FlowMeta { Id = e.Id!, Name = e.Name! })
                    .ToList();
            }
            catch (JsonException)
            {
                return [];
            }
        }

        var legacyData = settings.GetValue("FlowEditor", "data");
        if (!string.IsNullOrWhiteSpace(legacyData))
        {
            return
            [
                new FlowMeta { Id = "legacy-default", Name = "默认流程" },
            ];
        }

        return [];
    }

    public static string? FlowNameById(string id)
    {
        return LoadFlows().FirstOrDefault(f => f.Id == id)?.Name;
    }

    public static string? LoadFlowDataJson(string flowId)
    {
        var settings = new QtIniSettings();
        if (!settings.Exists)
            return null;

        settings.Reload();
        var flowsJson = settings.GetValue("FlowEditor", "flows");
        if (!string.IsNullOrWhiteSpace(flowsJson))
        {
            try
            {
                var entries = QtJsonCompat.Deserialize<List<FlowStoreEntry>>(flowsJson, JsonOptions);
                if (entries == null)
                    return null;

                var match = entries.FirstOrDefault(e => e.Id == flowId);
                return match?.Data;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        if (flowId == "legacy-default")
            return settings.GetValue("FlowEditor", "data");

        return null;
    }

    public static FlowGraph? LoadFlowGraph(string flowId)
    {
        var json = LoadFlowDataJson(flowId);
        return json == null ? null : FlowGraph.Parse(json);
    }

    public static void SaveFlows(IReadOnlyList<FlowStoreItem> flows)
    {
        var settings = new QtIniSettings();
        settings.Reload();

        var entries = flows
            .Where(flow => !string.IsNullOrWhiteSpace(flow.Id) && !string.IsNullOrWhiteSpace(flow.Name))
            .Select(flow => new FlowStoreEntry
            {
                Id = flow.Id,
                Name = flow.Name,
                Data = flow.DataJson ?? string.Empty,
            })
            .ToList();

        var json = JsonSerializer.Serialize(entries, JsonOptions);
        settings.SetValue("FlowEditor", "flows", json);
        settings.Save();
    }

    public sealed class FlowStoreItem
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public string? DataJson { get; init; }
    }

    private sealed class FlowStoreEntry
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Data { get; set; }
    }
}
