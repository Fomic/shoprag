namespace ShopRag.Domain.Entities;

/// <summary>A product review tied to an order that reached delivered status.</summary>
public sealed class ProductReview
{
    private ProductReview() { }

    public ProductReview(Guid productId, Guid customerId, Guid orderId, int rating, string comment)
    {
        Id = Guid.NewGuid();
        ProductId = productId == Guid.Empty ? throw new ArgumentException("Product ID is required.", nameof(productId)) : productId;
        CustomerId = customerId == Guid.Empty ? throw new ArgumentException("Customer ID is required.", nameof(customerId)) : customerId;
        OrderId = orderId == Guid.Empty ? throw new ArgumentException("Order ID is required.", nameof(orderId)) : orderId;
        SetContent(rating, comment);
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public Guid Id { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid OrderId { get; private set; }
    public int Rating { get; private set; }
    public string Comment { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? StoreReply { get; private set; }
    public DateTimeOffset? StoreReplyAt { get; private set; }
    public Product? Product { get; private set; }
    public Customer? Customer { get; private set; }
    public Order? Order { get; private set; }

    public void Update(int rating, string comment)
    {
        SetContent(rating, comment);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetStoreReply(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            StoreReply = null;
            StoreReplyAt = null;
            return;
        }
        var trimmed = reply.Trim();
        if (trimmed.Length > 2000) throw new ArgumentOutOfRangeException(nameof(reply), "Store reply cannot exceed 2000 characters.");
        StoreReply = trimmed;
        StoreReplyAt = DateTimeOffset.UtcNow;
    }

    private void SetContent(int rating, string comment)
    {
        if (rating is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(rating), "Rating must be between 1 and 5.");
        if (string.IsNullOrWhiteSpace(comment)) throw new ArgumentException("Review comment is required.", nameof(comment));
        var trimmedComment = comment.Trim();
        if (trimmedComment.Length > 2000) throw new ArgumentOutOfRangeException(nameof(comment), "Review comment cannot exceed 2000 characters.");
        Rating = rating;
        Comment = trimmedComment;
    }
}
