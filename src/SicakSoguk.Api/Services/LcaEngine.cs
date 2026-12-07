using SicakSoguk.Shared;

namespace SicakSoguk.Api.Services;

public sealed record LcaEvaluationResult(
    Temperature Temperature,
    int CommonDepth,
    string LcaNodeId,
    string TopCategoryId);

public sealed class LcaEngine
{
    private readonly MapCatalogService _catalog;

    public LcaEngine(MapCatalogService catalog)
    {
        _catalog = catalog;
    }

    public LcaEvaluationResult Evaluate(Difficulty difficulty, string secretLeafId, string guessLeafId)
    {
        var secretNode = _catalog.GetNode(difficulty, secretLeafId);
        var guessNode = _catalog.GetNode(difficulty, guessLeafId);

        if (!secretNode.IsLeaf)
            throw new InvalidOperationException("Gizli hedef mutlaka bir yaprak düğüm olmalıdır.");

        if (!guessNode.IsLeaf)
            throw new ArgumentException("Oyuncu tahmini mutlaka bir yaprak düğüm olmalıdır.");

        int maxDepth = _catalog.GetMaxDepth(difficulty);
        var secretPath = secretNode.AncestorPath;
        var guessPath = guessNode.AncestorPath;

        // Kök düğümden (index 0) aşağı doğru iki yolun ayrıldığı noktayı bul
        int commonDepth = 0;
        int limit = Math.Min(secretPath.Length, guessPath.Length);

        for (int i = 1; i < limit; i++)
        {
            if (secretPath[i] == guessPath[i])
                commonDepth = i;
            else
                break;
        }

        // Hedef derinliğinden ne kadar yukarıda kesiştiklerini hesapla
        int distanceFromTarget = maxDepth - commonDepth;

        Temperature temperature = distanceFromTarget switch
        {
            0 => Temperature.Exact,   // Tam isabet (Aynı yaprak)
            1 => Temperature.VeryHot, // Çok Sıcak (Aynı raf/askı/çekmece)
            2 => Temperature.Hot,     // Sıcak (Aynı mobilya/dolap)
            3 => Temperature.Warm,    // Ilık (Aynı oda)
            4 => Temperature.Cool,    // Serin (Aynı daire/kat veya yakın bölge)
            _ => Temperature.Ice      // Buz Gibi (5+ adım uzak, farklı blok/bölge)
        };

        // Blöf yüzleşmesinde rakiplere gösterilecek 1. seviye ana kategori (ör. Mutfak veya A Blok)
        string topCategoryId = guessPath.Length > 1 ? guessPath[1] : guessPath[0];
        string lcaNodeId = guessPath[commonDepth];

        return new LcaEvaluationResult(temperature, commonDepth, lcaNodeId, topCategoryId);
    }
}
