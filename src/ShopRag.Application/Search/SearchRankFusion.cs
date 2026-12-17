namespace ShopRag.Application.Search;

/// <summary>Combines lexical and vector result rankings without assuming comparable scores.</summary>
public static class SearchRankFusion
{
    public static IReadOnlyList<SearchResult> Merge(IReadOnlyList<SearchResult> semantic, IReadOnlyList<SearchResult> lexical, int limit)
    {
        const int rankConstant = 60;
        var ranks = new Dictionary<Guid, (SearchResult Result, double Score)>();
        Add(semantic);
        Add(lexical);
        return ranks.Values.OrderByDescending(item => item.Score)
            .ThenBy(item => item.Result.Sku, StringComparer.Ordinal).Take(limit)
            .Select(item => item.Result with { Score = item.Score }).ToArray();

        void Add(IReadOnlyList<SearchResult> results)
        {
            for (var index = 0; index < results.Count; index++)
            {
                var result = results[index];
                var score = 1d / (rankConstant + index + 1);
                ranks[result.ProductId] = ranks.TryGetValue(result.ProductId, out var previous)
                    ? (previous.Result, previous.Score + score) : (result, score);
            }
        }
    }
}
