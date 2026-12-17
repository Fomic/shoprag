namespace ShopRag.Application.Evaluation;

/// <summary>Standard ranking metrics for one search query.</summary>
public sealed record SearchEvaluationMetrics(double MeanReciprocalRank, double RecallAt1, double RecallAt5, double RecallAt10, double NdcgAt10);

/// <summary>Pure ranking metric calculations for graded product relevance judgments.</summary>
public static class RankingMetrics
{
    /// <summary>
    /// Calculates MRR, Recall@1/5/10, and graded NDCG@10.
    /// Relevance grades are 0 (not relevant) through 3 (highly relevant). MRR and recall use the specified cutoff.
    /// </summary>
    /// <param name="rankedSkus">Product SKUs in descending retrieval order.</param>
    /// <param name="relevanceGrades">SKU to relevance grade mapping for the query.</param>
    /// <param name="minimumRelevantGrade">Minimum grade for MRR and recall. Graded NDCG always uses all grades.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A relevance grade is outside 0–3.</exception>
    public static SearchEvaluationMetrics Calculate(IReadOnlyList<string> rankedSkus, IReadOnlyDictionary<string, int> relevanceGrades,
        int minimumRelevantGrade = 1)
    {
        ArgumentNullException.ThrowIfNull(rankedSkus);
        ArgumentNullException.ThrowIfNull(relevanceGrades);
        if (minimumRelevantGrade is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(minimumRelevantGrade));
        if (relevanceGrades.Any(pair => pair.Value is < 0 or > 3))
            throw new ArgumentOutOfRangeException(nameof(relevanceGrades), "Relevance grades must be between 0 and 3.");

        var grades = relevanceGrades.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        var relevantCount = grades.Count(pair => pair.Value >= minimumRelevantGrade);
        var reciprocalRank = 0d;
        for (var index = 0; index < rankedSkus.Count; index++)
        {
            if (grades.TryGetValue(rankedSkus[index], out var grade) && grade >= minimumRelevantGrade)
            {
                reciprocalRank = 1d / (index + 1);
                break;
            }
        }

        double RecallAt(int cutoff)
        {
            if (relevantCount == 0) return 0;
            var hits = rankedSkus.Take(cutoff).Distinct(StringComparer.OrdinalIgnoreCase)
                .Count(sku => grades.TryGetValue(sku, out var grade) && grade >= minimumRelevantGrade);
            return (double)hits / relevantCount;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dcg = rankedSkus.Take(10).Select((sku, index) =>
        {
            var grade = seen.Add(sku) ? grades.GetValueOrDefault(sku) : 0;
            return (Math.Pow(2, grade) - 1) / Math.Log2(index + 2);
        }).Sum();
        var idealDcg = grades.Values.OrderByDescending(grade => grade).Take(10).Select((grade, index) =>
            (Math.Pow(2, grade) - 1) / Math.Log2(index + 2)).Sum();
        var ndcg = idealDcg == 0 ? 0 : dcg / idealDcg;

        return new SearchEvaluationMetrics(reciprocalRank, RecallAt(1), RecallAt(5), RecallAt(10), ndcg);
    }
}
