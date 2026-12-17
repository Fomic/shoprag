namespace ShopRag.Application.Search;

public sealed class SearchBackendUnavailableException(string message) : InvalidOperationException(message);

/// <summary>Identifies the text role used by embedding models that distinguish queries and passages.</summary>
public enum EmbeddingInputType
{
    Query,
    Passage
}

/// <summary>Optional catalog restrictions for semantic search.</summary>
public sealed record SearchFilters(Guid? CategoryId = null, decimal? MinPrice = null, decimal? MaxPrice = null, Guid? ProductTypeId = null, string? Brand = null);

/// <summary>A catalog product ranked by semantic relevance.</summary>
public sealed record SearchResult(Guid ProductId, string Name, string Description, decimal Price, Guid CategoryId, string Sku, int StockQuantity, double Score, Guid? ProductTypeId = null, string? ProductTypeName = null, string? Brand = null, string? ImageUrl = null, decimal? OriginalPrice = null, bool IsFeatured = false);

/// <summary>Creates normalized vectors for queries and product passages.</summary>
public interface IEmbeddingService
{
    /// <summary>Creates an embedding for one input.</summary>
    Task<float[]> EmbedAsync(string text, EmbeddingInputType inputType, CancellationToken cancellationToken);

    /// <summary>Creates embeddings for a batch of inputs.</summary>
    Task<IReadOnlyList<float[]>> EmbedBatchAsync(IReadOnlyList<string> texts, EmbeddingInputType inputType, CancellationToken cancellationToken);
}

/// <summary>Finds products by vector similarity.</summary>
public interface ISearchService
{
    /// <summary>Identifies this implementation as the semantic or BM25 engine.</summary>
    string EngineName { get; }

    /// <summary>Returns products ordered by semantic relevance.</summary>
    Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK, SearchFilters? filters, CancellationToken cancellationToken);
}

/// <summary>Resolves an available search engine without initializing other engines.</summary>
public interface ISearchServiceResolver
{
    /// <summary>Returns a service by its engine name, or null if the name is unsupported.</summary>
    ISearchService? Resolve(string engineName);
}

/// <summary>Rebuilds the Elasticsearch catalog index from PostgreSQL products.</summary>
public interface IElasticProductIndexer
{
    /// <summary>Creates the index mapping and bulk indexes all catalog products.</summary>
    Task<int> ReindexAllAsync(CancellationToken cancellationToken);
}

/// <summary>Computes and stores embeddings for catalog products that are missing them.</summary>
public interface IProductEmbeddingIndexer
{
    /// <summary>Recomputes embeddings for all products and returns the number updated.</summary>
    Task<int> ReindexAllAsync(CancellationToken cancellationToken);
}
