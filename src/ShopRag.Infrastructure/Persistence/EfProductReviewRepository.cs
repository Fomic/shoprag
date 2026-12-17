using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Reviews;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence;

public sealed class EfProductReviewRepository(ShopDbContext dbContext) : IProductReviewRepository
{
    public Task<bool> ProductExistsAsync(Guid productId, CancellationToken cancellationToken) =>
        dbContext.Products.AnyAsync(product => product.Id == productId, cancellationToken);

    public async Task<(double AverageRating, int ReviewCount, IReadOnlyList<ProductReview> Reviews)> GetProductReviewsAsync(
        Guid productId, int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.ProductReviews.AsNoTracking().Where(review => review.ProductId == productId);
        var reviewCount = await query.CountAsync(cancellationToken);
        var averageRating = reviewCount == 0
            ? 0d
            : await query.AverageAsync(review => (double)review.Rating, cancellationToken);
        var reviews = await query.Include(review => review.Customer)
            .OrderByDescending(review => review.CreatedAt).ThenByDescending(review => review.Id)
            .Take(pageSize).ToListAsync(cancellationToken);
        return (averageRating, reviewCount, reviews);
    }

    public Task<ProductReview?> GetCustomerReviewAsync(Guid productId, Guid customerId, CancellationToken cancellationToken) =>
        dbContext.ProductReviews.Include(review => review.Customer)
            .FirstOrDefaultAsync(review => review.ProductId == productId && review.CustomerId == customerId, cancellationToken);

    public Task<Guid?> GetLatestDeliveredOrderIdAsync(Guid productId, Guid customerId, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(order => order.CustomerId == customerId && order.Status == OrderStatus.Delivered &&
                order.Items.Any(item => item.ProductId == productId))
            .OrderByDescending(order => order.CreatedAt)
            .Select(order => (Guid?)order.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(ProductReview review) => dbContext.ProductReviews.Add(review);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);
}
