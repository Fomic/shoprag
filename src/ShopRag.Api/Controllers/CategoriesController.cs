using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> GetCategories(CancellationToken cancellationToken) =>
        Ok(await dbContext.Categories.AsNoTracking().OrderBy(category => category.Name)
            .Select(category => new CategoryResponse(category.Id, category.Name)).ToArrayAsync(cancellationToken));
}

public sealed record CategoryResponse(Guid Id, string Name);
