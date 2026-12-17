using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;
using ShopRag.Application.Search;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Infrastructure.Search;

/// <summary>Searches the product catalog using pgvector cosine distance.</summary>
public sealed class PgVectorSearchService(ShopDbContext dbContext, IEmbeddingService embeddingService) : ISearchService
{
    /// <inheritdoc />
    public string EngineName => "semantic";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK, SearchFilters? filters, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (topK is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(topK), "topK must be between 1 and 100.");
        if (filters?.MinPrice is not null && filters.MaxPrice is not null && filters.MinPrice > filters.MaxPrice)
            throw new ArgumentException("Minimum price cannot exceed maximum price.", nameof(filters));

        var vector = new Vector(await embeddingService.EmbedAsync(query, EmbeddingInputType.Query, cancellationToken));
        var products = dbContext.Products.AsNoTracking().Include(product => product.ProductType).Where(product => product.Embedding != null);
        if (filters?.CategoryId is not null) products = products.Where(product => product.CategoryId == filters.CategoryId);
        if (filters?.ProductTypeId is not null) products = products.Where(product => product.ProductTypeId == filters.ProductTypeId);
        if (!string.IsNullOrWhiteSpace(filters?.Brand)) products = products.Where(product => product.Brand == filters.Brand);
        var now = DateTimeOffset.UtcNow;
        products = products.WherePriceBetween(filters?.MinPrice, filters?.MaxPrice, now);

        var results = await products
            .OrderBy(product => product.Embedding!.CosineDistance(vector))
            .Take(topK)
            .Select(product => new { Product = product, Score = 1d - product.Embedding!.CosineDistance(vector) })
            .ToListAsync(cancellationToken);
        return results.Select(item => new SearchResult(item.Product.Id, item.Product.Name, item.Product.Description, item.Product.PriceAt(now),
            item.Product.CategoryId, item.Product.Sku, item.Product.StockQuantity, item.Score, item.Product.ProductTypeId,
            item.Product.ProductType?.Name, item.Product.Brand, item.Product.ImageUrl, item.Product.OriginalPriceAt(now), item.Product.IsFeatured)).ToArray();
    }
}
