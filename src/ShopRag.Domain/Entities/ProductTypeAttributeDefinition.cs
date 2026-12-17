namespace ShopRag.Domain.Entities;

/// <summary>A characteristic that may or must be provided for a product type.</summary>
public sealed class ProductTypeAttributeDefinition
{
    private ProductTypeAttributeDefinition() { }

    public ProductTypeAttributeDefinition(Guid productTypeId, string name, bool isRequired, bool isFilterable)
    {
        Id = Guid.NewGuid();
        ProductTypeId = productTypeId == Guid.Empty ? throw new ArgumentException("Product type ID is required.", nameof(productTypeId)) : productTypeId;
        SetDetails(name, isRequired, isFilterable);
    }

    public Guid Id { get; private set; }
    public Guid ProductTypeId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public bool IsRequired { get; private set; }
    public bool IsFilterable { get; private set; }
    public ProductType? ProductType { get; private set; }

    public void SetDetails(string name, bool isRequired, bool isFilterable)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Attribute name is required.", nameof(name)) : name.Trim();
        IsRequired = isRequired;
        IsFilterable = isFilterable;
    }
}
