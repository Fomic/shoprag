using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Search;

namespace ShopRag.Api.Controllers;

/// <summary>Administration endpoint for rebuilding the BM25 catalog index.</summary>
[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/reindex-elastic")]
public sealed class AdminElasticController(IElasticProductIndexer indexer) : ControllerBase
{
    /// <summary>Recreates the Elasticsearch index and bulk indexes all products.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReindexElasticResponse>> Reindex(CancellationToken cancellationToken)
    {
        var indexedCount = await indexer.ReindexAllAsync(cancellationToken);
        return Ok(new ReindexElasticResponse(indexedCount));
    }
}

/// <summary>Summary of a BM25 index rebuild.</summary>
public sealed record ReindexElasticResponse(int IndexedCount);
