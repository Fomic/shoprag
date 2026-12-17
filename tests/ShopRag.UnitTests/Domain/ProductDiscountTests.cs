using ShopRag.Domain.Entities;

namespace ShopRag.UnitTests.Domain;

public sealed class ProductDiscountTests
{
    [Fact]
    public void ScheduledPriceIsValidOnlyInTheConfiguredIntervalAndOrdersKeepTheirPrice()
    {
        var now = DateTimeOffset.Parse("2026-12-05T10:00:00Z");
        var start = now.AddHours(1);
        var end = now.AddHours(2);
        var product = new Product("Scheduled", "Description", 100m, Guid.NewGuid(), "SCHEDULE", 3);
        product.SetDiscount(20, start, end, now);
        Assert.Equal(100m, product.PriceAt(start.AddTicks(-1)));
        Assert.Null(product.OriginalPriceAt(now));
        Assert.Equal(80m, product.PriceAt(start));
        Assert.Equal(100m, product.OriginalPriceAt(start));
        Assert.Equal(80m, product.PriceAt(end.AddTicks(-1)));
        Assert.Equal(100m, product.PriceAt(end));
        var order = new Order(Guid.NewGuid(), "Buyer", "buyer@example.test", "+380501234567", "Test");
        order.AddItem(product, 1, start);
        Assert.Equal(80m, order.Total);
        product.SetDiscount(null);
        Assert.Null(product.DiscountStartsAt);
        Assert.Null(product.DiscountEndsAt);
        Assert.Equal(80m, order.Total);
    }

    [Fact]
    public void RejectsInvalidDatesWithoutChangingAnExistingDiscount()
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product("Scheduled", "Description", 100m, Guid.NewGuid(), "DATES", 3);
        product.SetDiscount(10);
        Assert.Throws<ArgumentException>(() => product.SetDiscount(50, now.AddHours(2), now.AddHours(1), now));
        Assert.Throws<ArgumentException>(() => product.SetDiscount(50, null, now.AddSeconds(-1), now));
        Assert.Equal(90m, product.Price);
        Assert.Null(product.DiscountEndsAt);
    }

    [Fact]
    public void EditingProductTextPreservesScheduledPricing()
    {
        var now = DateTimeOffset.UtcNow;
        var product = new Product("Scheduled", "Description", 100m, Guid.NewGuid(), "EDIT", 3);
        product.SetDiscount(10, now.AddHours(1), now.AddHours(2));
        product.UpdateDetails("Edited", "New description", 100m, product.CategoryId, product.Sku, 3);
        Assert.Equal(90m, product.Price);
        Assert.Equal(now.AddHours(2), product.DiscountEndsAt);
        Assert.Equal(100m, product.PriceAt(now));
    }

    [Fact]
    public void ChangingAndRemovingDiscountAlwaysUsesBasePrice()
    {
        var product = new Product("Test", "Description", 1000m, Guid.NewGuid(), "DISCOUNT", 4);
        product.SetDiscount(15);
        Assert.Equal(850m, product.Price);
        Assert.Equal(1000m, product.OriginalPrice);
        product.SetDiscount(20);
        Assert.Equal(800m, product.Price);
        product.SetDiscount(20);
        Assert.Equal(800m, product.Price);
        product.SetDiscount(null);
        Assert.Equal(1000m, product.Price);
        Assert.Null(product.OriginalPrice);
    }

    [Fact]
    public void DiscountRoundsToKopiykasAndRetainsEmbedding()
    {
        var product = new Product("Test", "Description", 99.99m, Guid.NewGuid(), "ROUND", 2);
        product.SetEmbedding(new float[1024]);
        product.SetDiscount(15);
        Assert.Equal(84.99m, product.Price);
        Assert.NotNull(product.Embedding);
        Assert.Throws<ArgumentOutOfRangeException>(() => product.SetDiscount(100));
        Assert.Throws<ArgumentOutOfRangeException>(() => product.SetDiscount(-1));
        Assert.Equal(84.99m, product.Price);
    }
}
