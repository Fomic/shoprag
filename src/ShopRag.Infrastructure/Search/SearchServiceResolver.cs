using Microsoft.Extensions.DependencyInjection;
using ShopRag.Application.Search;

namespace ShopRag.Infrastructure.Search;

/// <summary>Creates only the selected search engine for a request.</summary>
public sealed class SearchServiceResolver(IServiceProvider services) : ISearchServiceResolver
{
    /// <inheritdoc />
    public ISearchService? Resolve(string engineName) => engineName.ToLowerInvariant() switch
    {
        "semantic" => services.GetRequiredService<PgVectorSearchService>(),
        "bm25" => services.GetRequiredService<ElasticSearchService>(),
        _ => null
    };
}
