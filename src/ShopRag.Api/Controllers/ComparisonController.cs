using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using ShopRag.Application.Assistant;
using ShopRag.Application.Store;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/comparison")]
public sealed class ComparisonController(ShopDbContext db, IStoreService store, IChatClient chat, AssistantOptions options,
    ILogger<ComparisonController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ComparisonResponse>> Get([FromQuery] Guid[] ids, CancellationToken cancellationToken) =>
        Ok(await LoadAsync(ids, cancellationToken));

    [HttpPost("ask")]
    public async Task<ActionResult<AssistantAnswer>> Ask(ComparisonQuestion input, CancellationToken cancellationToken)
    {
        if (input.ProductIds is null || input.ProductIds.Length < 2 || string.IsNullOrWhiteSpace(input.Question))
            throw new ArgumentException("Виберіть від двох до чотирьох товарів і введіть запитання.");
        var comparison = await LoadAsync(input.ProductIds, cancellationToken);
        var products = comparison.Items.Select(item => new AssistantContextProduct(item.Product.Id, item.Product.Sku,
            item.Product.Name, item.Product.Brand, null, comparison.ProductTypeName, item.Product.Description,
            item.Product.Price, item.Product.StockQuantity, item.Attributes.ToDictionary(attribute => attribute.Name, attribute => attribute.Value))).ToArray();
        var context = AssistantContextBuilder.PrepareSelected(input.Question, products);
        if (context.CatalogReply is { } direct)
            return Ok(new AssistantAnswer(direct.Content, direct.Products.Select(product => product.ProductId).ToArray()));
        ChatMessage[] messages = [new(ChatRole.System, context.SystemMessage), new(ChatRole.User, input.Question.Trim())];
        ChatResponse answer;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        try
        {
            answer = await chat.GetResponseAsync(messages, new ChatOptions
            {
                MaxOutputTokens = options.MaxOutputTokens, ResponseFormat = AssistantReplyText.StructuredFormat
            }, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Problem(statusCode: 503, title: "Асистент не встиг відповісти. Спробуйте ще раз пізніше.");
        }
        catch (Exception exception) when (exception is HttpRequestException or Google.GenAI.ServerError or Google.GenAI.ClientError or Google.GenAI.ApiException)
        {
            logger.LogWarning("Comparison assistant provider unavailable ({ErrorType}).", exception.GetType().Name);
            return Problem(statusCode: 503, title: "Сервіс асистента тимчасово недоступний. Порівняння характеристик працює.");
        }
        var reply = AssistantReplyText.ParseStructured(answer.Text, context.Products, context.Recommendation);
        if (reply is null)
            return Problem(statusCode: 502, title: "Асистент не повернув відповідь. Спробуйте ще раз.");
        return Ok(new AssistantAnswer(reply.Content, reply.Products.Select(product => product.ProductId).ToArray()));
    }

    private async Task<ComparisonResponse> LoadAsync(Guid[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length is < 1 or > 4 || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Виберіть від одного до чотирьох різних товарів.");
        var products = await db.Products.AsNoTracking().Include(product => product.ProductType)
            .Include(product => product.Attributes).Where(product => ids.Contains(product.Id)).ToListAsync(cancellationToken);
        if (products.Count != ids.Length) throw new StoreNotFoundException("Один із товарів більше не доступний у каталозі.");
        var type = products[0].ProductTypeId;
        if (type is null || products[0].ProductType?.Name == "Інше" || products.Any(product => product.ProductTypeId != type))
            throw new StoreConflictException("Можна порівнювати лише товари одного типу.");
        var items = new List<ComparisonItem>();
        foreach (var id in ids)
        {
            var product = products.Single(product => product.Id == id);
            items.Add(new ComparisonItem(await store.GetProductAsync(id, cancellationToken), product.Attributes
                .OrderBy(attribute => attribute.Name).Select(attribute => new ProductAttributeInput(attribute.Name, attribute.Value)).ToArray()));
        }
        return new ComparisonResponse(type.Value, products[0].ProductType!.Name, items);
    }
}

public sealed record ComparisonResponse(Guid ProductTypeId, string ProductTypeName, IReadOnlyList<ComparisonItem> Items);
public sealed record ComparisonItem(ProductDto Product, IReadOnlyList<ProductAttributeInput> Attributes);
public sealed record ComparisonQuestion([param: Required] Guid[] ProductIds,
    [param: Required, StringLength(2000, MinimumLength = 1)] string Question);
