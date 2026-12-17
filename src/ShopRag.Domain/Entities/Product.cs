namespace ShopRag.Domain.Entities;

/// <summary>A catalog product and its stock and pricing details.</summary>
public sealed class Product
{
    private Product() { }

    public Product(string name, string description, decimal price, Guid categoryId, string sku, int stockQuantity, DateTimeOffset? createdAt = null, Guid? productTypeId = null, string? brand = null, string? imageUrl = null, decimal? originalPrice = null, bool isFeatured = false)
    {
        Id = Guid.NewGuid();
        SetName(name);
        Description = description ?? throw new ArgumentNullException(nameof(description));
        SetPrice(price);
        CategoryId = categoryId;
        Sku = string.IsNullOrWhiteSpace(sku) ? throw new ArgumentException("SKU is required.", nameof(sku)) : sku.Trim();
        SetStockQuantity(stockQuantity);
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;
        ProductTypeId = productTypeId == Guid.Empty ? throw new ArgumentException("Product type ID cannot be empty.", nameof(productTypeId)) : productTypeId;
        SetBrand(brand);
        SetImageUrl(imageUrl);
        SetOriginalPrice(originalPrice);
        IsFeatured = isFeatured;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public decimal? OriginalPrice { get; private set; }
    public DateTimeOffset? DiscountStartsAt { get; private set; }
    public DateTimeOffset? DiscountEndsAt { get; private set; }

    public bool HasActiveDiscountAt(DateTimeOffset now) => OriginalPrice > Price &&
        (DiscountStartsAt is null || DiscountStartsAt <= now) && (DiscountEndsAt is null || now < DiscountEndsAt);

    public decimal PriceAt(DateTimeOffset now) => HasActiveDiscountAt(now) ? Price : OriginalPrice ?? Price;
    public decimal? OriginalPriceAt(DateTimeOffset now) => HasActiveDiscountAt(now) ? OriginalPrice : null;
    public bool IsFeatured { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid? ProductTypeId { get; private set; }
    public string? Brand { get; private set; }
    public string? ImageUrl { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public int StockQuantity { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public float[]? Embedding { get; private set; }
    public Category? Category { get; private set; }
    public ProductType? ProductType { get; private set; }
    public ICollection<ProductAttribute> Attributes { get; private set; } = new List<ProductAttribute>();
    public ICollection<ProductReview> Reviews { get; private set; } = new List<ProductReview>();

    public void SetPrice(decimal price)
    {
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be greater than zero.");
        Price = price;
    }

    public void SetStockQuantity(int stockQuantity)
    {
        if (stockQuantity < 0) throw new ArgumentOutOfRangeException(nameof(stockQuantity), "Stock quantity cannot be negative.");
        StockQuantity = stockQuantity;
    }

    public void DecreaseStock(int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (quantity > StockQuantity) throw new InvalidOperationException("Insufficient stock.");
        StockQuantity -= quantity;
    }

    /// <summary>Returns a positive quantity of units to available stock.</summary>
    public void IncreaseStock(int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        StockQuantity = checked(StockQuantity + quantity);
    }

    public void SetDiscount(decimal? percent, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null, DateTimeOffset? now = null)
    {
        if (percent is < 0 or >= 100) throw new ArgumentOutOfRangeException(nameof(percent), "Знижка має бути від 0 до 99,99%.");
        var basePrice = OriginalPrice ?? Price;
        if (percent is null or 0)
        {
            Price = basePrice;
            OriginalPrice = null;
            DiscountStartsAt = null;
            DiscountEndsAt = null;
            return;
        }
        var discounted = decimal.Round(basePrice * (1 - percent.Value / 100), 2, MidpointRounding.AwayFromZero);
        if (discounted <= 0 || discounted >= basePrice)
            throw new ArgumentException("Знижка має зменшувати ціну щонайменше на 0,01 грн.", nameof(percent));
        var current = now ?? DateTimeOffset.UtcNow;
        if (endsAt is not null && (endsAt <= (startsAt ?? current) || endsAt <= current))
            throw new ArgumentException("Кінець знижки має бути пізніше початку та поточного часу.", nameof(endsAt));
        OriginalPrice = basePrice;
        Price = discounted;
        DiscountStartsAt = startsAt?.ToUniversalTime();
        DiscountEndsAt = endsAt?.ToUniversalTime();
    }

    public void UpdateDetails(string name, string description, decimal price, Guid categoryId, string sku, int stockQuantity, Guid? productTypeId = null, string? brand = null, string? imageUrl = null, decimal? originalPrice = null, bool isFeatured = false)
    {
        var previousSearchFields = (Name, Description, CategoryId, Sku, ProductTypeId, Brand);
        var now = DateTimeOffset.UtcNow;
        var keepSchedule = (DiscountStartsAt.HasValue || DiscountEndsAt.HasValue) && price == PriceAt(now) && originalPrice == OriginalPriceAt(now);
        SetName(name);
        Description = description ?? throw new ArgumentNullException(nameof(description));
        if (!keepSchedule) SetPrice(price);
        CategoryId = categoryId;
        Sku = string.IsNullOrWhiteSpace(sku) ? throw new ArgumentException("SKU is required.", nameof(sku)) : sku.Trim();
        SetStockQuantity(stockQuantity);
        ProductTypeId = productTypeId == Guid.Empty ? throw new ArgumentException("Product type ID cannot be empty.", nameof(productTypeId)) : productTypeId;
        SetBrand(brand);
        SetImageUrl(imageUrl);
        if (!keepSchedule)
        {
            SetOriginalPrice(originalPrice);
            DiscountStartsAt = null;
            DiscountEndsAt = null;
        }
        IsFeatured = isFeatured;
        if (previousSearchFields != (Name, Description, CategoryId, Sku, ProductTypeId, Brand))
            Embedding = null;
    }

    public IReadOnlyList<ProductAttribute> ReplaceAttributes(IEnumerable<(string Name, string Value)> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var replacement = attributes.Select(attribute => new ProductAttribute(Id, attribute.Name, attribute.Value)).ToArray();
        if (Attributes.Count == replacement.Length &&
            Attributes.Select(attribute => (attribute.Name, attribute.Value)).ToHashSet()
                .SetEquals(replacement.Select(attribute => (attribute.Name, attribute.Value))))
            return [];

        Attributes.Clear();
        foreach (var attribute in replacement)
            Attributes.Add(attribute);
        Embedding = null;
        return replacement;
    }

    public void AssignProductType(Guid? productTypeId)
    {
        if (productTypeId == Guid.Empty) throw new ArgumentException("Product type ID cannot be empty.", nameof(productTypeId));
        if (ProductTypeId == productTypeId) return;
        ProductTypeId = productTypeId;
        Embedding = null;
    }

    private void SetBrand(string? brand) => Brand = string.IsNullOrWhiteSpace(brand) ? null : brand.Trim();

    private void SetOriginalPrice(decimal? originalPrice)
    {
        if (originalPrice is <= 0) throw new ArgumentOutOfRangeException(nameof(originalPrice), "Original price must be greater than zero.");
        if (originalPrice is not null && originalPrice <= Price)
            throw new ArgumentException("Original price must be greater than the current price.", nameof(originalPrice));
        OriginalPrice = originalPrice;
    }

    private void SetImageUrl(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl)) { ImageUrl = null; return; }
        var value = imageUrl.Trim();
        if (value.Length > 1000) throw new ArgumentOutOfRangeException(nameof(imageUrl), "Image URL cannot exceed 1000 characters.");
        if (value.StartsWith("/uploads/products/", StringComparison.Ordinal) ||
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            ImageUrl = value;
            return;
        }
        throw new ArgumentException("Image URL must be a local path or an HTTPS URL.", nameof(imageUrl));
    }

    public void SetEmbedding(float[]? embedding)
    {
        if (embedding is not null && embedding.Length != 1024)
            throw new ArgumentException("Embedding must contain exactly 1024 values.", nameof(embedding));
        Embedding = embedding?.ToArray();
    }

    private void SetName(string name) => Name = string.IsNullOrWhiteSpace(name)
        ? throw new ArgumentException("Product name is required.", nameof(name))
        : name.Trim();
}
