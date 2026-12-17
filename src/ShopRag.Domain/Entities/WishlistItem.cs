namespace ShopRag.Domain.Entities;

/// <summary>A product saved by a customer for later.</summary>
public sealed class WishlistItem
{
    private WishlistItem() { }

    public WishlistItem(Guid customerId, Guid productId)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID is required.", nameof(customerId));
        if (productId == Guid.Empty) throw new ArgumentException("Product ID is required.", nameof(productId));
        CustomerId = customerId;
        ProductId = productId;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid CustomerId { get; private set; }
    public Guid ProductId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Customer? Customer { get; private set; }
    public Product? Product { get; private set; }
}
