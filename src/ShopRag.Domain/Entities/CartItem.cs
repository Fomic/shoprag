namespace ShopRag.Domain.Entities;

/// <summary>A product and quantity held in a cart, with the current unit price.</summary>
public sealed class CartItem
{
    private CartItem() { }
    internal CartItem(Guid cartId, Product product, int quantity)
    {
        Id = Guid.NewGuid();
        CartId = cartId;
        Product = product;
        ProductId = product.Id;
        ProductName = product.Name;
        UnitPrice = product.PriceAt(DateTimeOffset.UtcNow);
        SetQuantity(quantity);
    }
    public Guid Id { get; private set; }
    public Guid CartId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal LineTotal => UnitPrice * Quantity;
    public Cart? Cart { get; private set; }
    public Product? Product { get; private set; }
    internal void SetQuantity(int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");
        Quantity = quantity;
    }
}
