using Microsoft.AspNetCore.Mvc;
using ShopRag.Api.Delivery;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/delivery/novaposhta")]
public sealed class NovaPoshtaController(
    NovaPoshtaClient client,
    NovaPoshtaLocationDirectory locationDirectory,
    ILogger<NovaPoshtaController> logger) : ControllerBase
{
    [HttpGet("locations")]
    [ProducesResponseType<NovaPoshtaLocationDirectorySnapshot>(StatusCodes.Status200OK)]
    public ActionResult<NovaPoshtaLocationDirectorySnapshot> GetLocations() => Ok(locationDirectory.GetSnapshot());

    [HttpGet("cities")]
    [ProducesResponseType<IReadOnlyList<NovaPoshtaCity>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NovaPoshtaCity>>> SearchCities([FromQuery] string search, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(search) || search.Trim().Length < 2 || search.Length > 100)
            return BadRequest(new ProblemDetails { Title = "Enter between 2 and 100 characters to search for a settlement." });
        return await ExecuteLookup(() => client.SearchCitiesAsync(search.Trim(), cancellationToken));
    }

    [HttpGet("settlements/{settlementRef}/warehouses")]
    [ProducesResponseType<IReadOnlyList<NovaPoshtaWarehouse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NovaPoshtaWarehouse>>> SearchWarehouses(
        string settlementRef, [FromQuery] string? search, [FromQuery] int page = 1, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(settlementRef, out _))
            return BadRequest(new ProblemDetails { Title = "Settlement reference is invalid." });
        if (search?.Length > 100)
            return BadRequest(new ProblemDetails { Title = "Warehouse search cannot exceed 100 characters." });
        if (page < 1)
            return BadRequest(new ProblemDetails { Title = "Page must be at least 1." });
        return await ExecuteLookup(() => client.SearchWarehousesAsync(settlementRef, search, page, cancellationToken));
    }

    private async Task<ActionResult<T>> ExecuteLookup<T>(Func<Task<T>> lookup)
    {
        try
        {
            return Ok(await lookup());
        }
        catch (InvalidOperationException exception)
        {
            logger.LogWarning("Nova Poshta lookup is unavailable: {Message}", exception.Message);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Nova Poshta delivery is not configured."
            });
        }
        catch (HttpRequestException exception)
        {
            var rejectedKey = exception.StatusCode == System.Net.HttpStatusCode.Unauthorized;
            var rateLimited = exception.StatusCode == System.Net.HttpStatusCode.TooManyRequests;
            logger.LogWarning(exception, rejectedKey
                ? "Nova Poshta rejected the configured API key."
                : rateLimited ? "Nova Poshta rate limit was reached." : "Nova Poshta API request failed.");
            var statusCode = rateLimited ? StatusCodes.Status429TooManyRequests : StatusCodes.Status502BadGateway;
            return StatusCode(statusCode, new ProblemDetails
            {
                Status = statusCode,
                Title = rejectedKey
                    ? "Nova Poshta rejected the configured API key. Check the server secret and restart the API."
                    : rateLimited
                        ? "Nova Poshta is receiving too many requests. Wait a moment and try again."
                        : "Could not load Nova Poshta delivery locations."
            });
        }
        catch (TaskCanceledException exception) when (!HttpContext.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Nova Poshta API request timed out.");
            return StatusCode(StatusCodes.Status504GatewayTimeout, new ProblemDetails
            {
                Status = StatusCodes.Status504GatewayTimeout,
                Title = "Nova Poshta API request timed out."
            });
        }
    }
}
