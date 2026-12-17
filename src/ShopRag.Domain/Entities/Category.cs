namespace ShopRag.Domain.Entities;

/// <summary>A named group of catalog products.</summary>
public sealed class Category
{
    private Category() { }
    public Category(string name)
    {
        Id = Guid.NewGuid();
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Category name is required.", nameof(name)) : name.Trim();
    }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public ICollection<Product> Products { get; private set; } = new List<Product>();
    public ICollection<ProductType> ProductTypes { get; private set; } = new List<ProductType>();
}
