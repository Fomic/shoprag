using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Search;
using System.IO;

namespace ShopRag.Api.Controllers;

/// <summary>Administration endpoints for catalog embedding maintenance.</summary>
[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/reindex-embeddings")]
public sealed class AdminEmbeddingController(IProductEmbeddingIndexer indexer) : ControllerBase
{
    /// <summary>Recomputes passage embeddings for all catalog products.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReindexEmbeddingsResponse>> Reindex(CancellationToken cancellationToken)
    {
        try
        {
            var updatedCount = await indexer.ReindexAllAsync(cancellationToken);
            return Ok(new ReindexEmbeddingsResponse(updatedCount));
        }
        catch (FileNotFoundException)
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Embedding model is not installed",
                detail: "Run tools/setup-semantic-model.ps1, then restart the API.");
        }
    }
}

/// <summary>Summary of an embedding reindex operation.</summary>
public sealed record ReindexEmbeddingsResponse(int UpdatedCount);
