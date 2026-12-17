using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/reviews")]
public sealed class AdminReviewsController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminReviewPage>> GetReviews(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] Guid? customerId = null, CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100) return BadRequest(new ProblemDetails { Title = "Page must be positive and page size must be between 1 and 100." });
        var query = dbContext.ProductReviews.AsNoTracking();
        if (customerId is not null) query = query.Where(review => review.CustomerId == customerId);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.Include(review => review.Customer).Include(review => review.Product)
            .OrderByDescending(review => review.CreatedAt).ThenByDescending(review => review.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(review => new AdminReviewSummary(
                review.Id, review.ProductId, review.Product!.Name, review.CustomerId,
                review.Customer!.Name, review.Customer.Email, review.Rating, review.Comment,
                review.CreatedAt, review.UpdatedAt, review.StoreReply, review.StoreReplyAt))
            .ToArrayAsync(cancellationToken);
        return Ok(new AdminReviewPage(items, page, pageSize, totalCount));
    }

    [HttpPut("{reviewId:guid}/reply")]
    public async Task<ActionResult<AdminReviewSummary>> Reply(Guid reviewId, [FromBody] AdminReviewReplyRequest request, CancellationToken cancellationToken)
    {
        var review = await dbContext.ProductReviews.Include(item => item.Customer).Include(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == reviewId, cancellationToken);
        if (review is null) return NotFound();
        review.SetStoreReply(request.Reply);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(new AdminReviewSummary(review.Id, review.ProductId, review.Product!.Name, review.CustomerId,
            review.Customer!.Name, review.Customer.Email, review.Rating, review.Comment, review.CreatedAt,
            review.UpdatedAt, review.StoreReply, review.StoreReplyAt));
    }
}

public sealed class AdminReviewReplyRequest
{
    [Required, StringLength(2000, MinimumLength = 2)]
    public string Reply { get; init; } = string.Empty;
}

public sealed record AdminReviewSummary(Guid Id, Guid ProductId, string ProductName, Guid CustomerId,
    string CustomerName, string CustomerEmail, int Rating, string Comment, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, string? StoreReply, DateTimeOffset? StoreReplyAt);
public sealed record AdminReviewPage(IReadOnlyList<AdminReviewSummary> Items, int Page, int PageSize, int TotalCount);
