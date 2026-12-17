using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Reviews;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/products/{productId:guid}/reviews")]
public sealed class ProductReviewsController(IProductReviewService reviewService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ProductReviewsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductReviewsDto>> GetProductReviews(Guid productId, CancellationToken cancellationToken)
    {
        var reviews = await reviewService.GetProductReviewsAsync(productId, cancellationToken);
        return reviews is null ? NotFound() : Ok(reviews);
    }

    [Authorize]
    [HttpGet("mine")]
    [ProducesResponseType<MyProductReviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MyProductReviewDto>> GetMyReview(Guid productId, CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null) return Unauthorized();
        var review = await reviewService.GetMyReviewAsync(productId, customerId.Value, cancellationToken);
        return review is null ? NotFound() : Ok(review);
    }

    [Authorize]
    [HttpPut]
    [ProducesResponseType<ProductReviewDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductReviewDto>> SaveReview(
        Guid productId, [FromBody] SaveProductReviewRequest request, CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null) return Unauthorized();
        var review = await reviewService.SaveReviewAsync(productId, customerId.Value,
            new ProductReviewInput(request.Rating, request.Comment), cancellationToken);
        return review is null ? NotFound() : Ok(review);
    }

    private Guid? GetCustomerId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId) ? customerId : null;
}

public sealed class SaveProductReviewRequest
{
    [Range(1, 5)]
    public int Rating { get; init; }

    [Required, StringLength(2000, MinimumLength = 3)]
    public string Comment { get; init; } = string.Empty;
}
