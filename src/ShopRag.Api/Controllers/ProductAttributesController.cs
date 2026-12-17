using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/products/{productId:guid}/attributes")]
public sealed class ProductAttributesController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductAttributeResponse>>> GetAttributes(Guid productId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.Products.AnyAsync(product => product.Id == productId, cancellationToken);
        if (!exists) return NotFound();

        return Ok(await dbContext.ProductAttributes.AsNoTracking().Where(attribute => attribute.ProductId == productId)
            .OrderBy(attribute => attribute.Name)
            .Select(attribute => new ProductAttributeResponse(attribute.Name, attribute.Value)).ToArrayAsync(cancellationToken));
    }
}

public sealed record ProductAttributeResponse(string Name, string Value);
