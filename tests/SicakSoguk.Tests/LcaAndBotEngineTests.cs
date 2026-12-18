using SicakSoguk.Api.Engine;
using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using Xunit;

namespace SicakSoguk.Tests;

public sealed class LcaAndBotEngineTests
{
    private readonly MapCatalogService _catalog = new();
    private readonly LcaEngine _lcaEngine;
    private readonly SmartBotEngine _botEngine;

    public LcaAndBotEngineTests()
    {
        _lcaEngine = new LcaEngine(_catalog);
        _botEngine = new SmartBotEngine(_catalog);
    }

    [Theory]
    [InlineData(Difficulty.Easy, 4)]
    [InlineData(Difficulty.Medium, 5)]
    [InlineData(Difficulty.Hard, 7)]
    [InlineData(Difficulty.ExtraHard, 7)]
    public void MapCatalog_ShouldLoadAllDifficulties_WithExpectedMaxDepth(Difficulty difficulty, int expectedDepth)
    {
        int actualDepth = _catalog.GetMaxDepth(difficulty);
        var leaves = _catalog.GetAllLeafNodes(difficulty);

        Assert.Equal(expectedDepth, actualDepth);
        Assert.NotEmpty(leaves);
        Assert.All(leaves, leaf => Assert.Equal(expectedDepth, leaf.Depth));
    }

    [Fact]
    public void LcaEngine_SameLeaf_ShouldReturnExact_AndIncludeSpeedBonus()
    {
        const string secret = "hard_b1_f3_a12_bed_wrd_coat_blk";

        var eval = _lcaEngine.Evaluate(Difficulty.Hard, secret, secret);
        int basePoints = Scoring.PointsFor(eval.Temperature, remainingSeconds: 0);
        int pointsWithBonus = Scoring.PointsFor(eval.Temperature, remainingSeconds: 12);

        Assert.Equal(Temperature.Exact, eval.Temperature);
        Assert.Equal(7, eval.CommonDepth);
        Assert.Equal(1000, basePoints);
        Assert.True(pointsWithBonus > basePoints);
    }


    [Fact]
    public void LcaEngine_SiblingLeaves_ShouldReturnVeryHot()
    {
        // İkisi de hard_b1_f3_a12_bed_wrd_coat altında (depth 6 kesişimi -> 7 - 6 = 1 adım)
        const string secret = "hard_b1_f3_a12_bed_wrd_coat_blk";
        const string guess = "hard_b1_f3_a12_bed_wrd_coat_gry";

        var eval = _lcaEngine.Evaluate(Difficulty.Hard, secret, guess);

        Assert.Equal(Temperature.VeryHot, eval.Temperature);
        Assert.Equal(6, eval.CommonDepth);
        Assert.Equal("hard_b1", eval.TopCategoryId);
    }


    [Fact]
    public void LcaEngine_DifferentMainBranches_ShouldReturnCoolOnEasy_AndIceOnMedium()
    {
        var easyLeaves = _catalog.GetAllLeafNodes(Difficulty.Easy);
        var easyFirstBranch = easyLeaves.First();
        var easyOtherBranch = easyLeaves.First(l => l.AncestorPath[1] != easyFirstBranch.AncestorPath[1]);

        var easyEval = _lcaEngine.Evaluate(Difficulty.Easy, easyFirstBranch.Id, easyOtherBranch.Id);
        Assert.Equal(Temperature.Cool, easyEval.Temperature);
        Assert.Equal(0, easyEval.CommonDepth);

        var mediumLeaves = _catalog.GetAllLeafNodes(Difficulty.Medium);
        var medFirstBranch = mediumLeaves.First();
        var medOtherBranch = mediumLeaves.First(l => l.AncestorPath[1] != medFirstBranch.AncestorPath[1]);

        var medEval = _lcaEngine.Evaluate(Difficulty.Medium, medFirstBranch.Id, medOtherBranch.Id);
        Assert.Equal(Temperature.Ice, medEval.Temperature);
        Assert.Equal(0, medEval.CommonDepth);
    }


    [Fact]
    public void SmartBotEngine_AfterVeryHotHint_ShouldOnlyPickSiblingLeaf()
    {
        const string firstGuess = "hard_b1_f3_a12_bed_wrd_coat_blk";
        var history = new List<BotMoveRecord>
        {
            new(firstGuess, Temperature.VeryHot)
        };

        // 20 kez çalıştırıp botun her seferinde aynı parent altındaki komşu yaprağı seçtiğini doğrula
        var firstGuessNode = _catalog.GetNode(Difficulty.Hard, firstGuess);

        for (int i = 0; i < 20; i++)
        {
            string nextLeafId = _botEngine.ChooseNextLeaf(Difficulty.Hard, history);
            var nextNode = _catalog.GetNode(Difficulty.Hard, nextLeafId);

            Assert.NotEqual(firstGuess, nextLeafId);
            Assert.Equal(firstGuessNode.ParentId, nextNode.ParentId);
        }
    }
}
