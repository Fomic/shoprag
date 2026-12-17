using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/brands")]
public sealed class BrandsController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<string>>> Get(CancellationToken cancellationToken) =>
        Ok(await dbContext.Products.AsNoTracking().Where(product => product.Brand != null && product.Brand != "")
            .Select(product => product.Brand!).Distinct().OrderBy(brand => brand).ToArrayAsync(cancellationToken));
}
