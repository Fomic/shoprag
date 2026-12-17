using System.Linq.Expressions;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence;

public static class ProductPricing
{
    public static Expression<Func<Product, decimal>> At(DateTimeOffset now) => product =>
        product.OriginalPrice != null && (product.DiscountStartsAt == null || product.DiscountStartsAt <= now) &&
        (product.DiscountEndsAt == null || product.DiscountEndsAt > now) ? product.Price : product.OriginalPrice ?? product.Price;

    public static IQueryable<Product> WherePriceBetween(this IQueryable<Product> products, decimal? min, decimal? max, DateTimeOffset now)
    {
        var price = At(now);
        if (min is { } minimum) products = products.Where(Expression.Lambda<Func<Product, bool>>(
            Expression.GreaterThanOrEqual(price.Body, Expression.Constant(minimum)), price.Parameters));
        if (max is { } maximum) products = products.Where(Expression.Lambda<Func<Product, bool>>(
            Expression.LessThanOrEqual(price.Body, Expression.Constant(maximum)), price.Parameters));
        return products;
    }
}
