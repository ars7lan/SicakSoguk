using System.Text.Json;
using SicakSoguk.Shared;

namespace SicakSoguk.Api.Services;

public sealed record IndexedMapNode(
    string Id,
    string? ParentId,
    int Depth,
    bool IsLeaf,
    string[] AncestorPath);

public sealed class MapCatalogService
{
    private sealed record CompiledMap(
        Difficulty Difficulty,
        int MaxDepth,
        IReadOnlyList<IndexedMapNode> OrderedNodes,
        IReadOnlyDictionary<string, IndexedMapNode> NodesById,
        IReadOnlyList<IndexedMapNode> LeafNodes);

    private readonly Dictionary<Difficulty, CompiledMap> _maps = new();
    private readonly Dictionary<string, Dictionary<string, string>> _locales = new(StringComparer.OrdinalIgnoreCase);

    public MapCatalogService()
    {
        LoadLocales();
        LoadAndIndexMap(Difficulty.Easy, "easy_map.json");
        LoadAndIndexMap(Difficulty.Medium, "medium_map.json");
        LoadAndIndexMap(Difficulty.Hard, "hard_map.json");
        LoadAndIndexMap(Difficulty.ExtraHard, Path.Combine("Packs", "samsun_map.json"));
    }

    private void LoadLocales()
    {
        var localesDir = Path.Combine(AppContext.BaseDirectory, "Locales");
        if (!Directory.Exists(localesDir))
            throw new DirectoryNotFoundException($"Locales klasörü bulunamadı: {localesDir}");

        foreach (var filePath in Directory.GetFiles(localesDir, "*.json"))
        {
            string localeCode = Path.GetFileNameWithoutExtension(filePath);
            string json = File.ReadAllText(filePath);
            var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                ?? throw new InvalidOperationException($"Dil dosyası okunamadı: {filePath}");

            _locales[localeCode] = dict;
        }

        var packsDir = Path.Combine(localesDir, "Packs");
        if (Directory.Exists(packsDir))
        {
            foreach (var filePath in Directory.GetFiles(packsDir, "*.json"))
            {
                string name = Path.GetFileNameWithoutExtension(filePath);
                int sep = name.LastIndexOf('_');
                if (sep < 0) continue;

                string localeCode = name[(sep + 1)..];
                if (!_locales.TryGetValue(localeCode, out var target))
                {
                    target = new Dictionary<string, string>();
                    _locales[localeCode] = target;
                }

                string json = File.ReadAllText(filePath);
                var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                    ?? throw new InvalidOperationException($"Paket dil dosyası okunamadı: {filePath}");

                foreach (var (k, v) in dict)
                    target[k] = v;
            }
        }
    }

    private void LoadAndIndexMap(Difficulty difficulty, string fileName)
    {
        var mapPath = Path.Combine(AppContext.BaseDirectory, "Maps", fileName);
        if (!File.Exists(mapPath))
            throw new FileNotFoundException($"Harita dosyası bulunamadı: {mapPath}");

        string json = File.ReadAllText(mapPath);

        // 1. Gün 2'de yazdığımız şema doğrulayıcıyı çalıştır (döngü/derinlik hatası varsa sunucu açılmadan yakala)
        MapSchemaValidator.Validate(json);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int maxDepth = root.GetProperty("maxDepth").GetInt32();
        var nodesJson = root.GetProperty("nodes");

        var rawNodes = new List<(string Id, string? ParentId, int Depth, bool IsLeaf)>();
        var parentLookup = new Dictionary<string, string?>();

        foreach (var item in nodesJson.EnumerateArray())
        {
            string id = item.GetProperty("id").GetString()!;
            string? parentId = item.GetProperty("parentId").ValueKind == JsonValueKind.Null
                ? null
                : item.GetProperty("parentId").GetString();
            int depth = item.GetProperty("depth").GetInt32();
            bool isLeaf = item.TryGetProperty("leaf", out var leafProp) && leafProp.GetBoolean();

            rawNodes.Add((id, parentId, depth, isLeaf));
            parentLookup[id] = parentId;
        }

        // 2. Her düğüm için kökten kendisine uzanan AncestorPath dizisini önceden hesapla
        var orderedNodes = new List<IndexedMapNode>(rawNodes.Count);
        var nodesById = new Dictionary<string, IndexedMapNode>(rawNodes.Count);
        var leafNodes = new List<IndexedMapNode>();

        foreach (var raw in rawNodes)
        {
            var path = new List<string>(raw.Depth + 1);
            string? cursor = raw.Id;
            while (cursor is not null)
            {
                path.Add(cursor);
                cursor = parentLookup[cursor];
            }
            path.Reverse(); // [root, seviye1, seviye2, ..., kendisi] sırasına çevir

            var indexed = new IndexedMapNode(raw.Id, raw.ParentId, raw.Depth, raw.IsLeaf, path.ToArray());
            orderedNodes.Add(indexed);
            nodesById[raw.Id] = indexed;

            if (raw.IsLeaf)
                leafNodes.Add(indexed);
        }

        if (leafNodes.Count == 0)
            throw new InvalidOperationException($"{fileName} haritasında hiç yaprak (leaf) düğüm yok.");

        _maps[difficulty] = new CompiledMap(difficulty, maxDepth, orderedNodes, nodesById, leafNodes);
    }

    public int GetMaxDepth(Difficulty difficulty) => GetCompiledMap(difficulty).MaxDepth;
    public IReadOnlyList<IndexedMapNode> GetAllLeafNodes(Difficulty difficulty)
    => GetCompiledMap(difficulty).LeafNodes;


    public IndexedMapNode GetNode(Difficulty difficulty, string nodeId)
    {
        var map = GetCompiledMap(difficulty);
        if (!map.NodesById.TryGetValue(nodeId, out var node))
            throw new ArgumentException($"Haritada '{nodeId}' kimlikli düğüm bulunamadı.");

        return node;
    }

    public bool IsValidLeaf(Difficulty difficulty, string nodeId)
    {
        var map = GetCompiledMap(difficulty);
        return map.NodesById.TryGetValue(nodeId, out var node) && node.IsLeaf;
    }

    public string PickRandomSecretLeaf(Difficulty difficulty)
    {
        var map = GetCompiledMap(difficulty);
        int index = Random.Shared.Next(map.LeafNodes.Count);
        return map.LeafNodes[index].Id;
    }

    public IReadOnlyList<MapNodeDto> GetLocalizedMap(Difficulty difficulty, string locale = "tr")
    {
        var map = GetCompiledMap(difficulty);
        var activeDict = _locales.TryGetValue(locale, out var found)
            ? found
            : _locales["tr"];

        var result = new List<MapNodeDto>(map.OrderedNodes.Count);
        foreach (var node in map.OrderedNodes)
        {
            // Kök düğüm (depth 0) UI listesinde gösterilmez ama ağacın tepesidir
            string displayName = activeDict.TryGetValue(node.Id, out var text)
                ? text
                : node.Id;

            result.Add(new MapNodeDto(node.Id, node.ParentId, node.Depth, node.IsLeaf, displayName));
        }

        return result;
    }

    private CompiledMap GetCompiledMap(Difficulty difficulty)
    {
        if (!_maps.TryGetValue(difficulty, out var map))
            throw new NotSupportedException($"{difficulty} zorluk seviyesi henüz yüklenmedi.");

        return map;
    }
}
