using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Assistant;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Infrastructure.Assistant;

public sealed class EfAssistantCatalog(ShopDbContext dbContext) : IAssistantCatalog
{
    public async Task<IReadOnlyList<Product>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await Cards().Where(product => ids.Contains(product.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AssistantCatalogIdentity>> FindIdentitiesAsync(string[] terms, CancellationToken cancellationToken)
    {
        if (terms.Length == 0) return [];
        var patterns = terms.Select(term => $"%{term}%").ToArray();
        return await dbContext.Products.FromSql($"""
            SELECT * FROM "Products" WHERE "Name" ILIKE ANY ({patterns}) OR "Sku" ILIKE ANY ({patterns})
            """).AsNoTracking()
            .Select(product => new AssistantCatalogIdentity(product.Id, product.Sku, product.Name, product.Brand,
                product.ProductType == null ? null : product.ProductType.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetProductsOfTypeAsync(string typeName, CancellationToken cancellationToken)
    {
        var normalizedName = typeName.ToLowerInvariant();
        return await Cards().Where(product => product.ProductType != null && product.ProductType.Name.ToLower() == normalizedName)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Product> Cards() => dbContext.Products.AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.ProductType)
            .Include(product => product.Attributes);
}
