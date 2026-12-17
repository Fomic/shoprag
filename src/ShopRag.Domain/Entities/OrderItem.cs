namespace ShopRag.Domain.Entities;

/// <summary>A product snapshot and quantity in an order.</summary>
public sealed class OrderItem
{
    private OrderItem() { }
    internal OrderItem(Guid orderId, Guid productId, string productName, decimal unitPrice, int quantity)
    {
        Id = Guid.NewGuid(); OrderId = orderId; ProductId = productId; ProductName = productName;
        if (unitPrice <= 0) throw new ArgumentOutOfRangeException(nameof(unitPrice));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        UnitPrice = unitPrice; Quantity = quantity;
    }
    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal LineTotal => UnitPrice * Quantity;
    public Order? Order { get; private set; }
    public Product? Product { get; private set; }
}
