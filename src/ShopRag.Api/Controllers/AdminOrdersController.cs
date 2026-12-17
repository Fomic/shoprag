using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/orders")]
public sealed class AdminOrdersController(IStoreService storeService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<OrderPage>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderPage>> GetOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Ok(await storeService.GetAdminOrdersAsync(page, pageSize, cancellationToken));

    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<OrderDto>> UpdateStatus(
        Guid id,
        [FromBody] OrderStatusUpdateRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<OrderStatus>(request.Status, ignoreCase: true, out var status) || !Enum.IsDefined(status))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid order status",
                Detail = "Status must be Confirmed, Processing, Shipped, Delivered, or Cancelled."
            });
        }

        return Ok(await storeService.UpdateOrderStatusAsync(id, status, cancellationToken));
    }

    /// <summary>Adds or replaces shipment tracking details for an order.</summary>
    [HttpPut("{id:guid}/tracking")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDto>> UpdateTracking(
        Guid id,
        [FromBody] OrderTrackingUpdateRequest request,
        CancellationToken cancellationToken) =>
        Ok(await storeService.UpdateOrderTrackingAsync(id, request.CarrierName, request.TrackingNumber, request.TrackingUrl, cancellationToken));
}

public sealed record OrderStatusUpdateRequest(string Status);

public sealed class OrderTrackingUpdateRequest
{
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 1)]
    public string CarrierName { get; init; } = string.Empty;
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 1)]
    public string TrackingNumber { get; init; } = string.Empty;
    [System.ComponentModel.DataAnnotations.StringLength(500)]
    public string? TrackingUrl { get; init; }
}
