using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Search;

namespace ShopRag.Api.Controllers;

/// <summary>Catalog search endpoint with selectable search engine.</summary>
[ApiController]
[Route("api/search")]
public sealed class SemanticSearchController(ISearchServiceResolver searchServiceResolver) : ControllerBase
{
    /// <summary>Searches the catalog using semantic embeddings or Elasticsearch BM25.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<SearchResult>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SearchResult>>> Search(
        [FromQuery] string query,
        [FromQuery] string engine = "semantic",
        [FromQuery] int topK = 10,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] Guid? productTypeId = null,
        [FromQuery] string? brand = null,
        CancellationToken cancellationToken = default)
    {
        var searchService = searchServiceResolver.Resolve(engine);
        if (searchService is null)
            return BadRequest(new ProblemDetails { Title = "Unsupported search engine", Detail = "engine must be semantic or bm25.", Status = StatusCodes.Status400BadRequest });
        return Ok(await searchService.SearchAsync(query, topK, new SearchFilters(categoryId, minPrice, maxPrice, productTypeId, brand), cancellationToken));
    }
}
