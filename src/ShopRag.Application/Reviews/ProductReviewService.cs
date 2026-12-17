using ShopRag.Domain.Entities;

namespace ShopRag.Application.Reviews;

public sealed class ProductReviewService(IProductReviewRepository repository) : IProductReviewService
{
    private const int PublicPageSize = 50;

    public async Task<ProductReviewsDto?> GetProductReviewsAsync(Guid productId, CancellationToken cancellationToken)
    {
        if (!await repository.ProductExistsAsync(productId, cancellationToken)) return null;
        var result = await repository.GetProductReviewsAsync(productId, PublicPageSize, cancellationToken);
        return new ProductReviewsDto(result.AverageRating, result.ReviewCount, result.Reviews.Select(ToDto).ToArray());
    }

    public async Task<MyProductReviewDto?> GetMyReviewAsync(Guid productId, Guid customerId, CancellationToken cancellationToken)
    {
        if (!await repository.ProductExistsAsync(productId, cancellationToken)) return null;
        var review = await repository.GetCustomerReviewAsync(productId, customerId, cancellationToken);
        var deliveredOrderId = await repository.GetLatestDeliveredOrderIdAsync(productId, customerId, cancellationToken);
        return new MyProductReviewDto(deliveredOrderId is not null, review is not null, review is null ? null : ToDto(review));
    }

    public async Task<ProductReviewDto?> SaveReviewAsync(Guid productId, Guid customerId, ProductReviewInput input, CancellationToken cancellationToken)
    {
        if (!await repository.ProductExistsAsync(productId, cancellationToken)) return null;
        var deliveredOrderId = await repository.GetLatestDeliveredOrderIdAsync(productId, customerId, cancellationToken);
        if (deliveredOrderId is null) throw new ProductReviewNotEligibleException();

        var review = await repository.GetCustomerReviewAsync(productId, customerId, cancellationToken);
        if (review is null)
        {
            review = new ProductReview(productId, customerId, deliveredOrderId.Value, input.Rating, input.Comment);
            repository.Add(review);
        }
        else
        {
            review.Update(input.Rating, input.Comment);
        }

        await repository.SaveChangesAsync(cancellationToken);
        review = await repository.GetCustomerReviewAsync(productId, customerId, cancellationToken) ?? review;
        return ToDto(review);
    }

    private static ProductReviewDto ToDto(ProductReview review) => new(
        review.Id,
        review.Customer?.Name ?? "Покупець",
        review.Rating,
        review.Comment,
        review.CreatedAt,
        review.UpdatedAt,
        VerifiedPurchase: true,
        review.StoreReply,
        review.StoreReplyAt);
}
