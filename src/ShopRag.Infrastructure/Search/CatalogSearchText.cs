using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Search;

/// <summary>Builds the same catalog text for lexical indexing and passage embeddings.</summary>
internal static class CatalogSearchText
{
    public static string FromProduct(Product product)
    {
        var lines = new List<string> { product.Name, $"SKU: {product.Sku}" };
        if (product.Brand is not null) lines.Add($"Бренд: {product.Brand}");
        if (product.Category is not null) lines.Add($"Категорія: {product.Category.Name}");
        if (product.ProductType is not null) lines.Add($"Тип: {product.ProductType.Name}");
        lines.AddRange(product.Attributes.OrderBy(attribute => attribute.Name, StringComparer.Ordinal)
            .Select(attribute => $"{attribute.Name}: {attribute.Value}"));
        if (!string.IsNullOrWhiteSpace(product.Description)) lines.Add(product.Description);
        return string.Join('\n', lines);
    }
}
