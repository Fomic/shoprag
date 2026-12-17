using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/product-types")]
public sealed class ProductTypesController(ShopDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductTypeResponse>>> Get([FromQuery] Guid? categoryId, CancellationToken cancellationToken) =>
        Ok(await dbContext.ProductTypes.AsNoTracking().Include(type => type.AttributeDefinitions)
            .Where(type => categoryId == null || type.CategoryId == categoryId)
            .OrderBy(type => type.Name)
            .Select(type => new ProductTypeResponse(type.Id, type.CategoryId, type.Name,
                type.AttributeDefinitions.OrderBy(definition => definition.Name)
                    .Select(definition => new ProductTypeAttributeResponse(definition.Id, definition.Name, definition.IsRequired, definition.IsFilterable)).ToArray()))
            .ToArrayAsync(cancellationToken));
}

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/product-types")]
public sealed class AdminProductTypesController(ShopDbContext dbContext) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ProductTypeResponse>> Create(ProductTypeInput input, CancellationToken cancellationToken)
    {
        if (!await dbContext.Categories.AnyAsync(category => category.Id == input.CategoryId, cancellationToken)) return NotFound();
        var type = new ProductType(input.CategoryId, input.Name);
        EnsureUniqueAttributes(input.Attributes);
        ReplaceDefinitions(type, input.Attributes);
        dbContext.ProductTypes.Add(type);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Created($"/api/product-types?categoryId={input.CategoryId}", ToResponse(type));
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ProductTypeResponse>> Update(Guid id, ProductTypeInput input, CancellationToken cancellationToken)
    {
        var type = await dbContext.ProductTypes.Include(entity => entity.AttributeDefinitions).FirstOrDefaultAsync(entity => entity.Id == id, cancellationToken);
        if (type is null) return NotFound();
        if (type.CategoryId != input.CategoryId) return BadRequest(new ProblemDetails { Title = "Product type category cannot be changed." });
        EnsureUniqueAttributes(input.Attributes);
        type.Rename(input.Name);
        var existing = type.AttributeDefinitions.ToDictionary(definition => definition.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var inputAttribute in input.Attributes ?? [])
        {
            if (existing.Remove(inputAttribute.Name, out var definition))
                definition.SetDetails(inputAttribute.Name, inputAttribute.IsRequired, inputAttribute.IsFilterable);
            else
                type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, inputAttribute.Name, inputAttribute.IsRequired, inputAttribute.IsFilterable));
        }
        dbContext.ProductTypeAttributeDefinitions.RemoveRange(existing.Values);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(type));
    }

    private static void ReplaceDefinitions(ProductType type, IReadOnlyList<ProductTypeAttributeInput>? inputs)
    {
        foreach (var input in inputs ?? [])
            type.AttributeDefinitions.Add(new ProductTypeAttributeDefinition(type.Id, input.Name, input.IsRequired, input.IsFilterable));
    }

    private static void EnsureUniqueAttributes(IReadOnlyList<ProductTypeAttributeInput>? inputs)
    {
        if ((inputs ?? []).Any(attribute => string.IsNullOrWhiteSpace(attribute.Name)) ||
            (inputs ?? []).GroupBy(attribute => attribute.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new ArgumentException("Product characteristic names must be non-empty and unique.");
    }

    private static ProductTypeResponse ToResponse(ProductType type) => new(type.Id, type.CategoryId, type.Name,
        type.AttributeDefinitions.Select(definition => new ProductTypeAttributeResponse(definition.Id, definition.Name, definition.IsRequired, definition.IsFilterable)).ToArray());
}

public sealed record ProductTypeAttributeInput(string Name, bool IsRequired, bool IsFilterable);
public sealed record ProductTypeInput(Guid CategoryId, string Name, IReadOnlyList<ProductTypeAttributeInput>? Attributes);
public sealed record ProductTypeAttributeResponse(Guid Id, string Name, bool IsRequired, bool IsFilterable);
public sealed record ProductTypeResponse(Guid Id, Guid CategoryId, string Name, IReadOnlyList<ProductTypeAttributeResponse> Attributes);
