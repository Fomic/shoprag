using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Api.Authentication;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/orders/{orderId:guid}/returns")]
public sealed class ReturnsController(ShopDbContext db, IStoreService orders, IStoreRepository repository, OrderAccess orderAccess) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ReturnResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReturnResponse>>> List(Guid orderId,
        [FromHeader(Name = "X-Customer-Id")] Guid customerId, [FromHeader(Name = "X-Order-Access")] string? accessToken,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "private, no-store";
        await orderAccess.GetOrderAsync(orders, User, customerId, orderId, accessToken, cancellationToken);
        var requests = await db.ReturnRequests.AsNoTracking().Include(request => request.Items)
            .Where(request => request.OrderId == orderId).OrderByDescending(request => request.CreatedAt).ToListAsync(cancellationToken);
        return Ok(requests.Select(ReturnResponse.Map).ToArray());
    }

    [HttpPost]
    [ProducesResponseType<ReturnResponse>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ReturnResponse>> Create(Guid orderId, [FromBody] NewReturnRequest input,
        [FromHeader(Name = "X-Customer-Id")] Guid customerId, [FromHeader(Name = "X-Order-Access")] string? accessToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 2000
            || input.Items is null || input.Items.Count == 0 || input.Items.Any(item => item is null || item.Quantity < 1)
            || input.Items.Select(item => item.ProductId).Distinct().Count() != input.Items.Count)
            throw new ArgumentException("Provide a reason and the quantity for each product to return.");

        var created = await repository.ExecuteInTransactionAsync(async token =>
        {
            var order = await orderAccess.GetOrderAsync(orders, User, customerId, orderId, accessToken, token);
            if (order.Status != nameof(OrderStatus.Delivered))
                throw new StoreConflictException("Returns can be requested after delivery.");
            var ordered = order.Items.ToDictionary(item => item.ProductId);
            var reserved = await db.ReturnRequests.Where(request => request.OrderId == orderId && request.Status != ReturnRequestStatus.Rejected)
                .SelectMany(request => request.Items).GroupBy(item => item.ProductId)
                .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
                .ToDictionaryAsync(item => item.ProductId, item => item.Quantity, token);
            var items = new List<(Guid ProductId, string ProductName, int Quantity)>();
            foreach (var item in input.Items)
            {
                if (!ordered.TryGetValue(item.ProductId, out var product) ||
                    item.Quantity > product.Quantity - reserved.GetValueOrDefault(item.ProductId))
                    throw new StoreConflictException("The requested quantity is no longer eligible for return.");
                items.Add((item.ProductId, product.ProductName, item.Quantity));
            }
            var request = new ReturnRequest(orderId, input.Reason.Trim(), DateTimeOffset.UtcNow, items);
            db.ReturnRequests.Add(request);
            return ReturnResponse.Map(request);
        }, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }
}

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/returns")]
public sealed class AdminReturnsController(ShopDbContext db, IStoreRepository repository) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ReturnPage>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReturnPage>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new ArgumentException("Invalid page or page size.");
        var requests = db.ReturnRequests.AsNoTracking();
        var count = await requests.CountAsync(cancellationToken);
        var items = await requests.Include(request => request.Items)
            .OrderBy(request => request.Status != ReturnRequestStatus.Pending).ThenByDescending(request => request.CreatedAt)
            .ThenBy(request => request.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return Ok(new ReturnPage(items.Select(ReturnResponse.Map).ToArray(), page, pageSize, count));
    }

    [HttpPut("{id:guid}/decision")]
    [ProducesResponseType<ReturnResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReturnResponse>> Review(Guid id, [FromBody] ReturnDecision input, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ReturnRequestStatus>(input.Status, false, out var status) ||
            status is not (ReturnRequestStatus.Approved or ReturnRequestStatus.Rejected) ||
            string.IsNullOrWhiteSpace(input.Note) || input.Note.Trim().Length > 2000)
            throw new ArgumentException("Provide an approval or rejection and a note for the customer.");
        var response = await repository.ExecuteInTransactionAsync(async token =>
        {
            var request = await db.ReturnRequests.Include(item => item.Items).SingleOrDefaultAsync(item => item.Id == id, token)
                ?? throw new StoreNotFoundException("Return request was not found.");
            var note = input.Note.Trim();
            if (request.Status == status && request.ReviewNote == note) return ReturnResponse.Map(request);
            if (request.Status != ReturnRequestStatus.Pending) throw new StoreConflictException("The return has already been reviewed.");
            request.Review(status, note, DateTimeOffset.UtcNow);
            return ReturnResponse.Map(request);
        }, cancellationToken);
        return Ok(response);
    }
}

public sealed record NewReturnRequest(string Reason, IReadOnlyList<ReturnLine> Items);
public sealed record ReturnLine(Guid ProductId, int Quantity);
public sealed record ReturnDecision(string Status, string Note);
public sealed record ReturnItemResponse(Guid ProductId, string ProductName, int Quantity);
public sealed record ReturnPage(IReadOnlyList<ReturnResponse> Items, int Page, int PageSize, int TotalCount);
public sealed record ReturnResponse(Guid Id, Guid OrderId, string Status, string Reason, string? ReviewNote,
    DateTimeOffset CreatedAt, DateTimeOffset? ReviewedAt, IReadOnlyList<ReturnItemResponse> Items)
{
    internal static ReturnResponse Map(ReturnRequest request) => new(request.Id, request.OrderId, request.Status.ToString(),
        request.Reason, request.ReviewNote, request.CreatedAt, request.ReviewedAt,
        request.Items.Select(item => new ReturnItemResponse(item.ProductId, item.ProductName, item.Quantity)).ToArray());
}
