using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/cart")]
public sealed class CartController(IStoreService storeService, IValidator<CartItemInput> validator, ShopDbContext dbContext) : ControllerBase
{
    [HttpPost("anonymous")]
    public async Task<ActionResult<CartDto>> InitializeAnonymousCart([FromBody] AnonymousCartRequest request, CancellationToken cancellationToken)
    {
        var customerId = GetEffectiveCustomerId(request.CustomerId);
        if (customerId == Guid.Empty)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Customer ID is required." });
        }

        if (!await dbContext.Customers.AnyAsync(customer => customer.Id == customerId, cancellationToken))
        {
            var customer = new Customer("Anonymous", $"guest-{customerId:N}@anonymous.invalid");
            dbContext.Entry(customer).Property(entity => entity.Id).CurrentValue = customerId;
            dbContext.Customers.Add(customer);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Ok(await storeService.GetCartAsync(customerId, cancellationToken));
    }

    [HttpGet]
    public async Task<ActionResult<CartDto>> GetCart([FromHeader(Name = "X-Customer-Id")] Guid customerId, CancellationToken cancellationToken) =>
        Ok(await storeService.GetCartAsync(GetEffectiveCustomerId(customerId), cancellationToken));

    [HttpPost("items")]
    public async Task<ActionResult<CartDto>> AddItem(
        [FromHeader(Name = "X-Customer-Id")] Guid customerId,
        CartItemInput input,
        CancellationToken cancellationToken)
    {
        customerId = GetEffectiveCustomerId(customerId);
        var validation = await validator.ValidateAsync(input, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors.GroupBy(error => error.PropertyName)
                .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
            return BadRequest(new ValidationProblemDetails(errors));
        }
        return Ok(await storeService.AddCartItemAsync(customerId, input, cancellationToken));
    }

    [HttpPut("items/{id:guid}")]
    public async Task<ActionResult<CartDto>> UpdateItemQuantity(
        [FromHeader(Name = "X-Customer-Id")] Guid customerId,
        Guid id,
        [FromBody] CartItemQuantityRequest request,
        CancellationToken cancellationToken)
    {
        customerId = GetEffectiveCustomerId(customerId);
        if (request.Quantity < 1)
        {
            return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [nameof(request.Quantity)] = ["Quantity must be at least 1."]
            }));
        }

        return Ok(await storeService.UpdateCartItemAsync(customerId, id, request.Quantity, cancellationToken));
    }

    [HttpDelete("items/{id:guid}")]
    public async Task<ActionResult<CartDto>> RemoveItem(
        [FromHeader(Name = "X-Customer-Id")] Guid customerId,
        Guid id,
        CancellationToken cancellationToken) =>
        Ok(await storeService.RemoveCartItemAsync(GetEffectiveCustomerId(customerId), id, cancellationToken));

    [Authorize]
    [HttpPost("merge")]
    public async Task<ActionResult<CartDto>> MergeCart(
        [FromBody] MergeCartRequest request,
        CancellationToken cancellationToken)
    {
        var targetCustomerId = GetEffectiveCustomerId(Guid.Empty);
        return Ok(await storeService.MergeCartAsync(request.SourceCustomerId, targetCustomerId, cancellationToken));
    }

    private Guid GetEffectiveCustomerId(Guid requestedCustomerId)
    {
        if (User.Identity?.IsAuthenticated != true) return requestedCustomerId;
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountCustomerId)
            ? accountCustomerId
            : throw new InvalidOperationException("Authenticated session has no customer ID.");
    }
}

public sealed record AnonymousCartRequest(Guid CustomerId);
public sealed record CartItemQuantityRequest(int Quantity);
public sealed record MergeCartRequest(Guid SourceCustomerId);
