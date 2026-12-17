using ShopRag.Application.Evaluation;

namespace ShopRag.UnitTests.Evaluation;

public sealed class RankingMetricsTests
{
    [Fact]
    public void Calculate_MatchesClassicBinaryRelevanceExample()
    {
        var grades = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = 1,
            ["C"] = 1,
            ["D"] = 1
        };

        var metrics = RankingMetrics.Calculate(["B", "A", "C", "D"], grades);

        Assert.Equal(0.5, metrics.MeanReciprocalRank, 10);
        Assert.Equal(0, metrics.RecallAt1, 10);
        Assert.Equal(1, metrics.RecallAt5, 10);
        Assert.Equal(1, metrics.RecallAt10, 10);
        Assert.Equal(0.7327, metrics.NdcgAt10, 3);
    }

    [Fact]
    public void Calculate_UsesGradedGainForNdcg()
    {
        var grades = new Dictionary<string, int> { ["A"] = 3, ["B"] = 2, ["C"] = 1 };

        var metrics = RankingMetrics.Calculate(["B", "A", "C"], grades);

        var expectedDcg = 3d + 7d / Math.Log2(3) + 1d / Math.Log2(4);
        var idealDcg = 7d + 3d / Math.Log2(3) + 1d / Math.Log2(4);
        Assert.Equal(expectedDcg / idealDcg, metrics.NdcgAt10, 10);
        Assert.Equal(1, metrics.RecallAt10, 10);
    }

    [Fact]
    public void Calculate_ReturnsZerosWhenNoRelevantJudgmentsExist()
    {
        var metrics = RankingMetrics.Calculate(["A", "B"], new Dictionary<string, int> { ["A"] = 0 });

        Assert.Equal(new SearchEvaluationMetrics(0, 0, 0, 0, 0), metrics);
    }

    [Fact]
    public void Calculate_RejectsOutOfRangeGrades()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RankingMetrics.Calculate([], new Dictionary<string, int> { ["A"] = 4 }));
    }

    [Fact]
    public void Calculate_HonorsMinimumRelevantGradeWithoutChangingNdcg()
    {
        var grades = new Dictionary<string, int> { ["A"] = 1, ["B"] = 3, ["C"] = 2 };
        var metrics = RankingMetrics.Calculate(["A", "B"], grades, minimumRelevantGrade: 2);

        Assert.Equal(0.5, metrics.MeanReciprocalRank, 10);
        Assert.Equal(0, metrics.RecallAt1);
        Assert.Equal(0.5, metrics.RecallAt10, 10);
        Assert.Equal(RankingMetrics.Calculate(["A", "B"], grades).NdcgAt10, metrics.NdcgAt10, 10);
    }
}
