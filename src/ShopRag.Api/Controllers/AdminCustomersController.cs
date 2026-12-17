using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/customers")]
public sealed class AdminCustomersController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminCustomerPage>> GetCustomers(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100) return BadRequest(new ProblemDetails { Title = "Page must be positive and page size must be between 1 and 100." });
        var customers = dbContext.CustomerAccounts.AsNoTracking().Select(account => account.Customer);
        var totalCount = await customers.CountAsync(cancellationToken);
        var items = await customers.OrderBy(customer => customer.Name).ThenBy(customer => customer.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(customer => new AdminCustomerSummary(
                customer.Id,
                customer.Name,
                customer.Email,
                customer.Orders.Count,
                customer.Orders.Count(order => order.Status == ShopRag.Domain.Entities.OrderStatus.Delivered),
                customer.Reviews.Count))
            .ToArrayAsync(cancellationToken);
        return Ok(new AdminCustomerPage(items, page, pageSize, totalCount));
    }
}

public sealed record AdminCustomerSummary(Guid Id, string Name, string Email, int OrderCount, int DeliveredOrderCount, int ReviewCount);
public sealed record AdminCustomerPage(IReadOnlyList<AdminCustomerSummary> Items, int Page, int PageSize, int TotalCount);
