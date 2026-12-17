namespace ShopRag.Domain.Entities;

/// <summary>An active shopping cart belonging to a customer.</summary>
public sealed class Cart
{
    private readonly List<CartItem> _items = [];
    private Cart() { }
    public Cart(Guid customerId) { Id = Guid.NewGuid(); CustomerId = customerId; }
    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public Customer? Customer { get; private set; }
    public IReadOnlyCollection<CartItem> Items => _items.AsReadOnly();
    public decimal Total => _items.Sum(item => item.LineTotal);

    public void AddItem(Product product, int quantity)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be greater than zero.");
        var current = _items.FirstOrDefault(item => item.ProductId == product.Id);
        var total = (long)(current?.Quantity ?? 0) + quantity;
        if (total > product.StockQuantity) throw new InvalidOperationException("Requested quantity exceeds available stock.");
        if (current is null) _items.Add(new CartItem(Id, product, quantity));
        else current.SetQuantity((int)total);
    }

    public void SetItemQuantity(Guid itemId, Product product, int quantity)
    {
        var item = _items.Single(candidate => candidate.Id == itemId && candidate.ProductId == product.Id);
        if (quantity > product.StockQuantity) throw new InvalidOperationException("Requested quantity exceeds available stock.");
        item.SetQuantity(quantity);
    }

    public bool RemoveItem(Guid itemId)
    {
        var item = _items.FirstOrDefault(candidate => candidate.Id == itemId);
        return item is not null && _items.Remove(item);
    }

    public void Clear() => _items.Clear();
}
