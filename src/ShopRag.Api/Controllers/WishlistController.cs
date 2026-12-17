using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/wishlist")]
public sealed class WishlistController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<WishlistProductResponse>>> Get([FromHeader(Name = "X-Customer-Id")] Guid customerId, CancellationToken cancellationToken)
    {
        customerId = EffectiveCustomerId(customerId);
        await EnsureCustomer(customerId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var items = await dbContext.WishlistItems.AsNoTracking().Where(item => item.CustomerId == customerId)
            .OrderByDescending(item => item.CreatedAt).Select(item => new { Product = item.Product!,
                TypeName = item.Product!.ProductType == null ? null : item.Product.ProductType.Name,
                Rating = item.Product.Reviews.Any() ? item.Product.Reviews.Average(review => (double)review.Rating) : 0d,
                Count = item.Product.Reviews.Count() }).ToArrayAsync(cancellationToken);
        return Ok(items.Select(item => new WishlistProductResponse(item.Product.Id, item.Product.Name, item.Product.Description, item.Product.PriceAt(now), item.Product.CategoryId,
            item.Product.Sku, item.Product.StockQuantity, item.Product.CreatedAt, item.Product.ProductTypeId, item.TypeName, item.Product.Brand, item.Product.ImageUrl,
            item.Product.OriginalPriceAt(now), item.Product.IsFeatured, item.Rating, item.Count)).ToArray());
    }

    [HttpPost("items/{productId:guid}")]
    public async Task<IActionResult> Add(Guid productId, [FromHeader(Name = "X-Customer-Id")] Guid customerId, CancellationToken cancellationToken)
    {
        customerId = EffectiveCustomerId(customerId);
        await EnsureCustomer(customerId, cancellationToken);
        if (!await dbContext.Products.AnyAsync(product => product.Id == productId, cancellationToken)) return NotFound();
        if (!await dbContext.WishlistItems.AnyAsync(item => item.CustomerId == customerId && item.ProductId == productId, cancellationToken))
        {
            dbContext.WishlistItems.Add(new WishlistItem(customerId, productId));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        return NoContent();
    }

    [HttpDelete("items/{productId:guid}")]
    public async Task<IActionResult> Remove(Guid productId, [FromHeader(Name = "X-Customer-Id")] Guid customerId, CancellationToken cancellationToken)
    {
        customerId = EffectiveCustomerId(customerId);
        await dbContext.WishlistItems.Where(item => item.CustomerId == customerId && item.ProductId == productId).ExecuteDeleteAsync(cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpPost("merge")]
    public async Task<IActionResult> Merge([FromBody] MergeWishlistRequest request, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)) return Unauthorized();
        var items = await dbContext.WishlistItems.Where(item => item.CustomerId == request.SourceCustomerId).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            if (!await dbContext.WishlistItems.AnyAsync(saved => saved.CustomerId == customerId && saved.ProductId == item.ProductId, cancellationToken))
                dbContext.WishlistItems.Add(new WishlistItem(customerId, item.ProductId));
            dbContext.WishlistItems.Remove(item);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private Guid EffectiveCustomerId(Guid requested) => User.Identity?.IsAuthenticated == true
        ? Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var authenticated) ? authenticated : Guid.Empty
        : requested;

    private async Task EnsureCustomer(Guid id, CancellationToken cancellationToken)
    {
        if (id == Guid.Empty) throw new ArgumentException("Customer ID is required.");
        if (await dbContext.Customers.AnyAsync(customer => customer.Id == id, cancellationToken)) return;
        var guest = new Customer("Anonymous", $"guest-{id:N}@anonymous.invalid");
        dbContext.Entry(guest).Property(customer => customer.Id).CurrentValue = id;
        dbContext.Customers.Add(guest);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}

public sealed record MergeWishlistRequest(Guid SourceCustomerId);
public sealed record WishlistProductResponse(Guid Id, string Name, string Description, decimal Price, Guid CategoryId,
    string Sku, int StockQuantity, DateTimeOffset CreatedAt, Guid? ProductTypeId, string? ProductTypeName, string? Brand, string? ImageUrl,
    decimal? OriginalPrice, bool IsFeatured, double AverageRating, int ReviewCount);
