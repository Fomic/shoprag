using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Store;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/products")]
public sealed class ProductsController(IStoreService storeService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ProductPage>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductPage>> GetProducts(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] Guid? productTypeId = null,
        [FromQuery] string? brand = null,
        [FromQuery] double? minRating = null,
        [FromQuery] bool featuredOnly = false,
        [FromQuery] bool inStock = false,
        [FromQuery] string? sort = null,
        [FromQuery] string? attributes = null,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, string[]>? filters;
        try
        {
            filters = attributes is null ? null : JsonSerializer.Deserialize<Dictionary<string, string[]>>(attributes);
        }
        catch (JsonException)
        {
            return BadRequest(new ProblemDetails { Title = "Attributes must be a JSON object mapping names to arrays of values." });
        }

        var query = new ProductQuery(page, pageSize, categoryId, minPrice, maxPrice, productTypeId, brand, minRating,
            featuredOnly, inStock, sort, filters);
        return Ok(await storeService.GetProductsAsync(query, cancellationToken));
    }

    [HttpGet("facets")]
    [ProducesResponseType<CatalogFacets>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CatalogFacets>> GetFacets(
        [FromQuery] Guid? categoryId,
        [FromQuery] Guid? productTypeId,
        [FromQuery] double? minRating,
        CancellationToken cancellationToken) =>
        Ok(await storeService.GetCatalogFacetsAsync(new ProductQuery(CategoryId: categoryId, ProductTypeId: productTypeId,
            MinRating: minRating), cancellationToken));

    [HttpGet("ratings")]
    [ProducesResponseType<IReadOnlyList<ProductRatingSummary>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductRatingSummary>>> GetRatings(
        [FromQuery] Guid[] productIds, CancellationToken cancellationToken)
    {
        if (productIds.Length > 100) return BadRequest(new ProblemDetails { Title = "At most 100 product IDs can be requested." });
        return Ok(await storeService.GetRatingSummariesAsync(productIds.Distinct().ToArray(), cancellationToken));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ProductDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProductDto>> GetProduct(Guid id, CancellationToken cancellationToken) =>
        Ok(await storeService.GetProductAsync(id, cancellationToken));
}
