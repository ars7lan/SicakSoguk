using System.Text.Json;

namespace SicakSoguk.Api.Services;

public static class MapSchemaValidator
{
    public static void Validate(string jsonContent)
    {
        using var doc = JsonDocument.Parse(jsonContent);
        var root = doc.RootElement;
        int maxDepth = root.GetProperty("maxDepth").GetInt32();
        var nodesElement = root.GetProperty("nodes");

        var nodeMap = new Dictionary<string, (string? ParentId, int Depth, bool IsLeaf)>();

        // 1. Tekrarlayan ID kontrolü ve düğümleri belleğe alma
        foreach (var item in nodesElement.EnumerateArray())
        {
            string id = item.GetProperty("id").GetString()
                ?? throw new InvalidOperationException("Düğüm ID boş olamaz.");

            if (nodeMap.ContainsKey(id))
                throw new InvalidOperationException($"Tekrarlayan düğüm ID tespit edildi: {id}");

            string? parentId = item.GetProperty("parentId").ValueKind == JsonValueKind.Null
                ? null
                : item.GetProperty("parentId").GetString();

            int depth = item.GetProperty("depth").GetInt32();
            bool isLeaf = item.TryGetProperty("leaf", out var leafProp) && leafProp.GetBoolean();

            nodeMap[id] = (parentId, depth, isLeaf);
        }

        // 2. Döngü (Cycle), eksik üst düğüm ve derinlik tutarlılığı kontrolü
        foreach (var (id, info) in nodeMap)
        {
            var visited = new HashSet<string> { id };
            string? currentParent = info.ParentId;
            int calculatedDepth = 0;

            while (currentParent is not null)
            {
                if (!visited.Add(currentParent))
                    throw new InvalidOperationException($"Sonsuz döngü (cycle) tespit edildi: {id}");

                if (!nodeMap.TryGetValue(currentParent, out var parentInfo))
                    throw new InvalidOperationException($"Eksik üst düğüm (parentId): {currentParent}");

                calculatedDepth++;
                currentParent = parentInfo.ParentId;
            }

            if (calculatedDepth != info.Depth)
                throw new InvalidOperationException($"Derinlik uyuşmazlığı ({id}): Beklenen {calculatedDepth}, yazılan {info.Depth}");

            if (info.IsLeaf && info.Depth != maxDepth)
                throw new InvalidOperationException($"Yaprak düğüm ({id}) maxDepth ({maxDepth}) seviyesinde olmalı.");
        }
    }
}
