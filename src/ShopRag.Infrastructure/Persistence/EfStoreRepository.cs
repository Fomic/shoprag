using System.Data;
using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence;

public sealed class EfStoreRepository(ShopDbContext dbContext) : IStoreRepository
{
    public async Task<(IReadOnlyList<Product> Products, int TotalCount)> GetProductsAsync(ProductQuery query, CancellationToken cancellationToken)
    {
        var products = FilterProducts(query);
        var count = await products.CountAsync(cancellationToken);
        var ordered = query.Sort switch
        {
            "price-asc" => products.OrderBy(ProductPricing.At(DateTimeOffset.UtcNow)),
            "price-desc" => products.OrderByDescending(ProductPricing.At(DateTimeOffset.UtcNow)),
            "newest" => products.OrderByDescending(product => product.CreatedAt),
            "popular" => products.OrderByDescending(product => product.Reviews.Average(review => (double?)review.Rating) ?? 0)
                .ThenByDescending(product => product.Reviews.Count),
            _ => products.OrderBy(product => product.Name)
        };
        if (query.Sort is not null) ordered = ordered.ThenBy(product => product.Name);

        var page = await ordered.ThenBy(product => product.Id).Include(product => product.ProductType)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(cancellationToken);
        return (page, count);
    }

    public async Task<CatalogFacets> GetCatalogFacetsAsync(ProductQuery query, CancellationToken cancellationToken)
    {
        var products = FilterProducts(query);
        var maxPrice = await products.Select(ProductPricing.At(DateTimeOffset.UtcNow)).Select(price => (decimal?)price).MaxAsync(cancellationToken);
        var options = await (
            from product in products
            from attribute in product.Attributes
            join definition in dbContext.ProductTypeAttributeDefinitions
                on new { product.ProductTypeId, Name = attribute.Name.ToLower() }
                equals new { ProductTypeId = (Guid?)definition.ProductTypeId, Name = definition.Name.ToLower() }
            where definition.IsFilterable
            select new { definition.Name, attribute.Value })
            .Distinct().OrderBy(item => item.Name).ThenBy(item => item.Value).ToListAsync(cancellationToken);

        return new CatalogFacets(maxPrice, options.GroupBy(item => item.Name)
            .Select(group => new CatalogAttributeFacet(group.Key, group.Select(item => item.Value).ToArray())).ToArray());
    }

    private IQueryable<Product> FilterProducts(ProductQuery query)
    {
        var products = dbContext.Products.AsNoTracking().AsQueryable();
        if (query.CategoryId is not null) products = products.Where(product => product.CategoryId == query.CategoryId);
        if (query.ProductTypeId is not null) products = products.Where(product => product.ProductTypeId == query.ProductTypeId);
        if (!string.IsNullOrWhiteSpace(query.Brand)) products = products.Where(product => product.Brand == query.Brand);
        products = products.WherePriceBetween(query.MinPrice, query.MaxPrice, DateTimeOffset.UtcNow);
        if (query.MinRating is not null)
            products = products.Where(product => product.Reviews.Any() && product.Reviews.Average(review => (double)review.Rating) >= query.MinRating.Value);
        if (query.FeaturedOnly) products = products.Where(product => product.IsFeatured);
        if (query.InStock) products = products.Where(product => product.StockQuantity > 0);
        if (query.DiscountedOnly) products = products.Where(product => product.OriginalPrice > product.Price);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            products = products.Where(product => product.Name.ToLower().Contains(term) || product.Sku.ToLower().Contains(term));
        }
        if (query.Attributes is not null)
        {
            foreach (var (name, values) in query.Attributes)
            {
                if (values.Length == 0) continue;
                var normalizedName = name.ToLowerInvariant();
                products = products.Where(product => product.ProductType!.AttributeDefinitions.Any(definition =>
                    definition.IsFilterable && definition.Name.ToLower() == normalizedName) &&
                    product.Attributes.Any(attribute => attribute.Name.ToLower() == normalizedName && values.Contains(attribute.Value)));
            }
        }
        return products;
    }

    public async Task<IReadOnlyList<ProductRatingSummary>> GetRatingSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0) return [];
        return await dbContext.ProductReviews.AsNoTracking().Where(review => productIds.Contains(review.ProductId))
            .GroupBy(review => review.ProductId)
            .Select(group => new ProductRatingSummary(group.Key, group.Average(review => (double)review.Rating), group.Count()))
            .ToArrayAsync(cancellationToken);
    }

    public Task<Product?> GetProductAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Products.Include(product => product.ProductType).Include(product => product.Attributes)
            .FirstOrDefaultAsync(product => product.Id == id, cancellationToken);

    public Task<bool> CategoryExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Categories.AnyAsync(category => category.Id == id, cancellationToken);

    public Task<bool> ProductTypeBelongsToCategoryAsync(Guid typeId, Guid categoryId, CancellationToken cancellationToken) =>
        dbContext.ProductTypes.AnyAsync(type => type.Id == typeId && type.CategoryId == categoryId, cancellationToken);

    public async Task<Guid> GetOrCreateDefaultProductTypeIdAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var type = await dbContext.ProductTypes.Where(item => item.CategoryId == categoryId)
            .OrderBy(item => item.Name == "Інше" ? 0 : 1).ThenBy(item => item.Name).FirstOrDefaultAsync(cancellationToken);
        if (type is not null) return type.Id;
        type = new ProductType(categoryId, "Інше");
        dbContext.ProductTypes.Add(type);
        await dbContext.SaveChangesAsync(cancellationToken);
        return type.Id;
    }

    public async Task<IReadOnlyList<ProductTypeAttributeDefinition>> GetProductTypeAttributesAsync(Guid typeId, CancellationToken cancellationToken) =>
        await dbContext.ProductTypeAttributeDefinitions.AsNoTracking().Where(attribute => attribute.ProductTypeId == typeId).ToArrayAsync(cancellationToken);

    public Task<bool> SkuExistsAsync(string sku, Guid? exceptProductId, CancellationToken cancellationToken) =>
        dbContext.Products.AnyAsync(product => product.Sku == sku && (exceptProductId == null || product.Id != exceptProductId), cancellationToken);

    public void AddProduct(Product product) => dbContext.Products.Add(product);
    public void AddProductAttributes(IReadOnlyList<ProductAttribute> attributes) => dbContext.ProductAttributes.AddRange(attributes);
    public void RemoveProduct(Product product) => dbContext.Products.Remove(product);

    public Task<bool> CustomerExistsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Customers.AnyAsync(customer => customer.Id == id, cancellationToken);

    public Task<Cart?> GetCartAsync(Guid customerId, CancellationToken cancellationToken) =>
        dbContext.Carts.Include(cart => cart.Items).ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(cart => cart.CustomerId == customerId, cancellationToken);

    public void AddCart(Cart cart) => dbContext.Carts.Add(cart);
    public void AddOrder(Order order) => dbContext.Orders.Add(order);
    public void AddOrderConfirmation(OrderConfirmationNotification notification) => dbContext.OrderConfirmationNotifications.Add(notification);
    public async Task QueueOrderTrackingAsync(Order order, CancellationToken cancellationToken)
    {
        var trackingNumber = order.TrackingNumber!;
        if (await dbContext.OrderTrackingNotifications.AnyAsync(item =>
                item.OrderId == order.Id && item.TrackingNumber == trackingNumber, cancellationToken))
            return;
        var guestLink = await dbContext.OrderConfirmationNotifications.Where(item => item.OrderId == order.Id)
            .Select(item => (bool?)item.IncludeGuestLink).SingleOrDefaultAsync(cancellationToken);
        var includeGuestLink = guestLink ?? !await dbContext.CustomerAccounts.AnyAsync(account => account.CustomerId == order.CustomerId, cancellationToken);
        dbContext.OrderTrackingNotifications.Add(new OrderTrackingNotification(order.Id, trackingNumber, includeGuestLink, DateTimeOffset.UtcNow));
    }
    public void AddOrderStatusHistory(OrderStatusHistory history) => dbContext.OrderStatusHistory.Add(history);
    public Task<Order?> GetOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking().Include(order => order.Items).Include(order => order.StatusHistory.OrderBy(history => history.Sequence))
            .FirstOrDefaultAsync(order => order.Id == orderId && order.CustomerId == customerId, cancellationToken);
    public async Task<(IReadOnlyList<Order> Orders, int TotalCount)> GetCustomerOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var orders = dbContext.Orders.AsNoTracking().Where(order => order.CustomerId == customerId);
        var count = await orders.CountAsync(cancellationToken);
        var results = await orders.Include(order => order.Items).Include(order => order.StatusHistory.OrderBy(history => history.Sequence))
            .OrderByDescending(order => order.CreatedAt).ThenBy(order => order.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (results, count);
    }
    public async Task<(IReadOnlyList<Order> Orders, int TotalCount)> GetAdminOrdersAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        var orders = dbContext.Orders.AsNoTracking().AsQueryable();
        var count = await orders.CountAsync(cancellationToken);
        var results = await orders.Include(order => order.Items).Include(order => order.StatusHistory.OrderBy(history => history.Sequence))
            .OrderByDescending(order => order.CreatedAt).ThenBy(order => order.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (results, count);
    }
    public Task<Order?> GetOrderForUpdateAsync(Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.Include(order => order.Items).Include(order => order.StatusHistory.OrderBy(history => history.Sequence))
            .FirstOrDefaultAsync(order => order.Id == orderId, cancellationToken);
    public Task<Order?> GetCustomerOrderForUpdateAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.Include(order => order.Items).Include(order => order.StatusHistory.OrderBy(history => history.Sequence))
            .FirstOrDefaultAsync(order => order.CustomerId == customerId && order.Id == orderId, cancellationToken);
    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var result = await action(cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
