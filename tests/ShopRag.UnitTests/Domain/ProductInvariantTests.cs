using ShopRag.Domain.Entities;

namespace ShopRag.UnitTests.Domain;

public sealed class ProductInvariantTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_RejectsNonPositivePrice(decimal price) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewProduct(price: price));

    [Fact]
    public void Constructor_RejectsNegativeStock() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => NewProduct(stock: -1));

    [Fact]
    public void Setters_RejectInvalidPriceAndStock()
    {
        var product = NewProduct();
        Assert.Throws<ArgumentOutOfRangeException>(() => product.SetPrice(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => product.SetStockQuantity(-1));
    }

    [Fact]
    public void IncreaseStock_RequiresPositiveQuantityAndAddsReturnedUnits()
    {
        var product = NewProduct(stock: 3);

        product.IncreaseStock(4);

        Assert.Equal(7, product.StockQuantity);
        Assert.Throws<ArgumentOutOfRangeException>(() => product.IncreaseStock(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => product.IncreaseStock(-1));

        product.SetStockQuantity(int.MaxValue);
        Assert.Throws<OverflowException>(() => product.IncreaseStock(1));
        Assert.Equal(int.MaxValue, product.StockQuantity);
    }

    [Fact]
    public void Cart_TotalSumsLineTotalsAndMergesRepeatedProducts()
    {
        var productA = NewProduct(price: 12.50m);
        var productB = NewProduct(price: 3m);
        var cart = new Cart(Guid.NewGuid());

        cart.AddItem(productA, 2);
        cart.AddItem(productA, 1);
        cart.AddItem(productB, 4);

        Assert.Equal(49.50m, cart.Total);
        Assert.Equal(2, cart.Items.Count);
        Assert.Equal(3, cart.Items.Single(item => item.ProductId == productA.Id).Quantity);
    }

    private static Product NewProduct(decimal price = 10m, int stock = 5) =>
        new("Product", "Description", price, Guid.NewGuid(), "SKU-1", stock);
}
