using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Search;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Infrastructure.Search;

/// <summary>Computes and stores normalized embeddings for every product in bounded batches.</summary>
public sealed class ProductEmbeddingIndexer(ShopDbContext dbContext, IEmbeddingService embeddingService) : IProductEmbeddingIndexer
{
    private const int BatchSize = 32;

    /// <inheritdoc />
    public async Task<int> ReindexAllAsync(CancellationToken cancellationToken)
    {
        var offset = 0;
        var total = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var products = await dbContext.Products
                .Include(product => product.Category)
                .Include(product => product.ProductType)
                .Include(product => product.Attributes)
                .OrderBy(product => product.Id)
                .Skip(offset).Take(BatchSize).ToListAsync(cancellationToken);
            if (products.Count == 0) return total;
            await UpdateEmbeddingsAsync(products, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            total += products.Count;
            offset += products.Count;
            dbContext.ChangeTracker.Clear();
        }
    }

    public async Task UpdateEmbeddingsAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken)
    {
        foreach (var batch in products.Chunk(BatchSize))
        {
            var passages = batch.Select(CatalogSearchText.FromProduct).ToArray();
            var vectors = await embeddingService.EmbedBatchAsync(passages, EmbeddingInputType.Passage, cancellationToken);
            if (vectors.Count != batch.Length) throw new InvalidOperationException("Embedding service returned an unexpected batch size.");
            for (var index = 0; index < batch.Length; index++) batch[index].SetEmbedding(vectors[index]);
        }
    }
}
