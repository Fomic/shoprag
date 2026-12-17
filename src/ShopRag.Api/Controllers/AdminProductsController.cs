using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Store;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/products")]
public sealed class AdminProductsController(IStoreService storeService, IValidator<ProductInput> validator) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ProductPage>> GetProducts(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100,
        [FromQuery] string? search = null,
        [FromQuery] bool discountedOnly = false,
        CancellationToken cancellationToken = default) =>
        Ok(await storeService.GetProductsAsync(new ProductQuery(page, pageSize, Search: search, DiscountedOnly: discountedOnly), cancellationToken));

    [HttpPut("{id:guid}/discount")]
    public async Task<ActionResult<ProductDto>> SetDiscount(Guid id, ProductDiscountRequest input, CancellationToken cancellationToken) =>
        Ok(await storeService.SetProductDiscountAsync(id, input.Percent, cancellationToken, input.StartsAt, input.EndsAt));

    [HttpPost]
    [ProducesResponseType<ProductDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ProductDto>> CreateProduct(ProductInput input, CancellationToken cancellationToken)
    {
        var validationProblem = await ValidateAsync(input, cancellationToken);
        if (validationProblem is not null) return BadRequest(validationProblem);
        var product = await storeService.CreateProductAsync(input, cancellationToken);
        return Created($"/api/products/{product.Id}", product);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductDto>> UpdateProduct(Guid id, ProductInput input, CancellationToken cancellationToken)
    {
        var validationProblem = await ValidateAsync(input, cancellationToken);
        if (validationProblem is not null) return BadRequest(validationProblem);
        return Ok(await storeService.UpdateProductAsync(id, input, cancellationToken));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteProduct(Guid id, CancellationToken cancellationToken)
    {
        await storeService.DeleteProductAsync(id, cancellationToken);
        return NoContent();
    }

    private async Task<ValidationProblemDetails?> ValidateAsync(ProductInput input, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(input, cancellationToken);
        if (validation.IsValid) return null;
        var errors = validation.Errors.GroupBy(error => error.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
        return new ValidationProblemDetails(errors);
    }
}

public sealed record ProductDiscountRequest([param: System.ComponentModel.DataAnnotations.Range(typeof(decimal), "0", "99.99")] decimal? Percent,
    DateTimeOffset? StartsAt = null, DateTimeOffset? EndsAt = null);
