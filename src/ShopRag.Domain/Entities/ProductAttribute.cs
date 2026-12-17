namespace ShopRag.Domain.Entities;

/// <summary>A key-value property describing a product.</summary>
public sealed class ProductAttribute
{
    private ProductAttribute() { }
    public ProductAttribute(Guid productId, string name, string value)
    {
        Id = Guid.NewGuid();
        ProductId = productId;
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Attribute name is required.", nameof(name)) : name.Trim();
        Value = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Attribute value is required.", nameof(value)) : value.Trim();
    }
    public Guid Id { get; private set; }
    public Guid ProductId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;
    public Product? Product { get; private set; }
}
