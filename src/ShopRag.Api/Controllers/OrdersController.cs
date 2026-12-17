using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Api.Authentication;
using ShopRag.Api.Delivery;
using ShopRag.Application.Store;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IStoreService storeService, IValidator<CheckoutDetails> validator,
    CheckoutQuoteService quotes, OrderAccess orderAccess) : ControllerBase
{
    [HttpPost("quote")]
    [ProducesResponseType<CheckoutQuote>(StatusCodes.Status200OK)]
    public async Task<ActionResult<CheckoutQuote>> Quote([FromBody] QuoteDestination destination,
        [FromHeader(Name = "X-Customer-Id")] Guid customerId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await quotes.CreateAsync(OrderAccess.CustomerId(User, customerId), destination, cancellationToken));
        }
        catch (HttpRequestException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Could not verify the Nova Poshta delivery point.");
        }
    }

    [HttpPost]
    [ProducesResponseType<OrderDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<OrderDto>> CreateOrder(
        [FromBody] CheckoutDetails details,
        [FromHeader(Name = "X-Customer-Id")] Guid customerId,
        CancellationToken cancellationToken)
    {
        customerId = OrderAccess.CustomerId(User, customerId);
        CheckoutAcceptance? acceptance = null;
        if (!string.IsNullOrWhiteSpace(details.QuoteToken))
            (details, acceptance) = quotes.Accept(customerId, details);
        var validation = await validator.ValidateAsync(details, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors.GroupBy(error => error.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
            return BadRequest(new ValidationProblemDetails(errors));
        }
        var isGuest = User.Identity?.IsAuthenticated != true;
        var order = await storeService.CreateOrderAsync(customerId, details, cancellationToken, acceptance, isGuest);
        if (isGuest && acceptance is not null)
        {
            Response.Headers.CacheControl = "private, no-store";
            order = order with { GuestAccessToken = orderAccess.CreateGuestToken(order.Id, customerId) };
        }
        return StatusCode(StatusCodes.Status201Created, order);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderDto>> GetOrder(Guid id,
        [FromHeader(Name = "X-Customer-Id")] Guid customerId,
        [FromHeader(Name = "X-Order-Access")] string? accessToken, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        return Ok(await orderAccess.GetOrderAsync(storeService, User, customerId, id, accessToken, cancellationToken));
    }

    [Authorize]
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<OrderDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderDto>> CancelOrder(Guid id, CancellationToken cancellationToken) =>
        Ok(await storeService.CancelCustomerOrderAsync(OrderAccess.CustomerId(User, Guid.Empty), id, cancellationToken));

    [Authorize]
    [HttpGet]
    [ProducesResponseType<OrderPage>(StatusCodes.Status200OK)]
    public async Task<ActionResult<OrderPage>> GetMyOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        Ok(await storeService.GetCustomerOrdersAsync(OrderAccess.CustomerId(User, Guid.Empty), page, pageSize, cancellationToken));
}
