namespace ShopRag.Domain.Entities;

/// <summary>A specific kind of product within a catalog category.</summary>
public sealed class ProductType
{
    private ProductType() { }

    public ProductType(Guid categoryId, string name)
    {
        Id = Guid.NewGuid();
        CategoryId = categoryId == Guid.Empty ? throw new ArgumentException("Category ID is required.", nameof(categoryId)) : categoryId;
        Name = Required(name, nameof(name));
    }

    public Guid Id { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Category? Category { get; private set; }
    public ICollection<ProductTypeAttributeDefinition> AttributeDefinitions { get; private set; } = new List<ProductTypeAttributeDefinition>();
    public ICollection<Product> Products { get; private set; } = new List<Product>();

    public void Rename(string name) => Name = Required(name, nameof(name));

    private static string Required(string value, string parameterName) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Value is required.", parameterName) : value.Trim();
}
