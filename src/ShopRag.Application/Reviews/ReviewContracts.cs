using ShopRag.Domain.Entities;

namespace ShopRag.Application.Reviews;

public sealed record ProductReviewInput(int Rating, string Comment);
public sealed record ProductReviewDto(Guid Id, string CustomerName, int Rating, string Comment, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, bool VerifiedPurchase, string? StoreReply = null, DateTimeOffset? StoreReplyAt = null);
public sealed record ProductReviewsDto(double AverageRating, int ReviewCount, IReadOnlyList<ProductReviewDto> Reviews);
public sealed record MyProductReviewDto(bool CanReview, bool HasReviewed, ProductReviewDto? Review);

public interface IProductReviewRepository
{
    Task<bool> ProductExistsAsync(Guid productId, CancellationToken cancellationToken);
    Task<(double AverageRating, int ReviewCount, IReadOnlyList<ProductReview> Reviews)> GetProductReviewsAsync(Guid productId, int pageSize, CancellationToken cancellationToken);
    Task<ProductReview?> GetCustomerReviewAsync(Guid productId, Guid customerId, CancellationToken cancellationToken);
    Task<Guid?> GetLatestDeliveredOrderIdAsync(Guid productId, Guid customerId, CancellationToken cancellationToken);
    void Add(ProductReview review);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IProductReviewService
{
    Task<ProductReviewsDto?> GetProductReviewsAsync(Guid productId, CancellationToken cancellationToken);
    Task<MyProductReviewDto?> GetMyReviewAsync(Guid productId, Guid customerId, CancellationToken cancellationToken);
    Task<ProductReviewDto?> SaveReviewAsync(Guid productId, Guid customerId, ProductReviewInput input, CancellationToken cancellationToken);
}

public sealed class ProductReviewNotEligibleException() : Exception("A review is allowed only after this product has been delivered in one of your orders.");
