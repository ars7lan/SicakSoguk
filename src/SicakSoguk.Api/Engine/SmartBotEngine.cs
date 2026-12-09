using SicakSoguk.Api.Services;
using SicakSoguk.Shared;

namespace SicakSoguk.Api.Engine;

public sealed record BotMoveRecord(string GuessLeafId, Temperature Temperature);

public sealed class SmartBotEngine
{
    private readonly MapCatalogService _catalog;

    public SmartBotEngine(MapCatalogService catalog)
    {
        _catalog = catalog;
    }

    public string ChooseNextLeaf(Difficulty difficulty, IReadOnlyList<BotMoveRecord> history)
    {
        var allLeaves = _catalog.GetAllLeafNodes(difficulty);
        var triedIds = history.Select(h => h.GuessLeafId).ToHashSet();

        var untriedLeaves = allLeaves
            .Where(leaf => !triedIds.Contains(leaf.Id))
            .ToList();

        // Tüm yapraklar denendiyse güvenlik için herhangi bir yaprağı döndür
        if (untriedLeaves.Count == 0)
            return allLeaves[Random.Shared.Next(allLeaves.Count)].Id;

        // İlk turda henüz ipucu yoktur; rastgele bir yaprak seç
        if (history.Count == 0)
            return untriedLeaves[Random.Shared.Next(untriedLeaves.Count)].Id;

        int maxDepth = _catalog.GetMaxDepth(difficulty);

        // Geçmişteki TÜM turların sıcaklık ipuçlarıyla uyumlu aday yaprakları filtrele
        var consistentCandidates = untriedLeaves
            .Where(candidate => MatchesAllHistory(difficulty, maxDepth, candidate, history))
            .ToList();

        if (consistentCandidates.Count > 0)
            return consistentCandidates[Random.Shared.Next(consistentCandidates.Count)].Id;

        // Uç durumda en azından son turun sıcaklık ipucuna uyan adaylara bak
        var latestRecord = history[^1];
        var latestCandidates = untriedLeaves
            .Where(candidate => MatchesSingleRecord(difficulty, maxDepth, candidate, latestRecord))
            .ToList();

        if (latestCandidates.Count > 0)
            return latestCandidates[Random.Shared.Next(latestCandidates.Count)].Id;

        return untriedLeaves[Random.Shared.Next(untriedLeaves.Count)].Id;
    }

    private bool MatchesAllHistory(
        Difficulty difficulty,
        int maxDepth,
        IndexedMapNode candidate,
        IReadOnlyList<BotMoveRecord> history)
    {
        foreach (var record in history)
        {
            if (!MatchesSingleRecord(difficulty, maxDepth, candidate, record))
                return false;
        }
        return true;
    }

    private bool MatchesSingleRecord(
        Difficulty difficulty,
        int maxDepth,
        IndexedMapNode candidate,
        BotMoveRecord record)
    {
        var previousGuess = _catalog.GetNode(difficulty, record.GuessLeafId);
        int commonDepth = ComputeCommonDepth(previousGuess.AncestorPath, candidate.AncestorPath);
        int distance = maxDepth - commonDepth;

        return record.Temperature switch
        {
            Temperature.Exact => distance == 0,
            Temperature.VeryHot => distance == 1,
            Temperature.Hot => distance == 2,
            Temperature.Warm => distance == 3,
            Temperature.Cool => distance == 4,
            Temperature.Ice => distance >= 5,
            _ => true
        };
    }

    private static int ComputeCommonDepth(string[] pathA, string[] pathB)
    {
        int common = 0;
        int limit = Math.Min(pathA.Length, pathB.Length);

        for (int i = 1; i < limit; i++)
        {
            if (pathA[i] == pathB[i])
                common = i;
            else
                break;
        }

        return common;
    }
}
