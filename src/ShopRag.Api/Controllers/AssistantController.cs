using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShopRag.Api.Authentication;
using ShopRag.Application.Assistant;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/assistant")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AssistantController(IConversationRepository conversations, AssistantChatOwner owners) : ControllerBase
{
    public const string GenerationPolicy = "AssistantGeneration";
    private const int RecentMessageCount = 20;
    private static readonly TimeSpan GenerationTimeout = TimeSpan.FromSeconds(120);

    [HttpGet("conversation")]
    public async Task<ActionResult<AssistantHistory>> GetConversation(CancellationToken cancellationToken)
    {
        var owner = owners.Resolve(HttpContext, issueGuestCookie: true);
        if (owner is null) return Unauthorized();
        var id = await conversations.FindCurrentAsync(owner, cancellationToken);
        return Ok(await ReadHistoryAsync(owner, id, cancellationToken));
    }

    [HttpPost("conversation")]
    [Consumes("application/json")]
    public async Task<ActionResult<AssistantHistory>> OpenConversation(CancellationToken cancellationToken)
    {
        var owner = owners.Resolve(HttpContext);
        if (owner is null) return Unauthorized();
        var id = await conversations.OpenAsync(owner, cancellationToken);
        return Ok(await ReadHistoryAsync(owner, id, cancellationToken));
    }

    [HttpDelete("conversation/{conversationId:guid}")]
    public async Task<IActionResult> DeleteConversation(Guid conversationId, CancellationToken cancellationToken)
    {
        var owner = owners.Resolve(HttpContext);
        if (owner is not null) await conversations.DeleteAsync(owner, conversationId, cancellationToken);
        return NoContent();
    }

    [HttpPost("ask")]
    [EnableRateLimiting(GenerationPolicy)]
    [ProducesResponseType<AssistantAskResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AssistantAskResponse>> Ask([FromBody] AssistantAskRequest request,
        [FromServices] IAssistantService assistant, CancellationToken cancellationToken)
    {
        var question = request.UserMessage.Trim();
        if (request.ConversationId == Guid.Empty || request.RequestId == Guid.Empty || question.Length == 0)
            return BadRequest();

        var owner = owners.Resolve(HttpContext);
        if (owner is null || await conversations.FindCurrentAsync(owner, cancellationToken) != request.ConversationId)
            return NotFound();

        var id = request.ConversationId;
        var reservation = Guid.NewGuid();
        var acquired = await conversations.TryStartAsync(id, reservation,
            DateTimeOffset.UtcNow + GenerationTimeout + TimeSpan.FromSeconds(15), cancellationToken);
        try
        {
            var previous = await conversations.FindExchangeAsync(id, request.RequestId, cancellationToken);
            if (previous is not null)
                return previous.Question.Content == question ? Ok(ToResponse(id, previous)) : Conflict();
            if (!acquired) return Conflict();

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(GenerationTimeout);
            var reply = await assistant.AskAsync(id, question, deadline.Token);
            var exchange = await conversations.SaveExchangeAsync(id, reservation, request.RequestId, question, reply, deadline.Token);
            if (exchange is null) return NotFound();
            acquired = false;
            return Ok(ToResponse(id, exchange));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status504GatewayTimeout);
        }
        finally
        {
            if (acquired) await conversations.ReleaseAsync(id, reservation, CancellationToken.None);
        }
    }

    private async Task<AssistantHistory> ReadHistoryAsync(string owner, Guid? id, CancellationToken cancellationToken) =>
        new(id, id is { } chatId ? await conversations.GetRecentMessagesAsync(chatId, RecentMessageCount, cancellationToken) : [],
            owner.StartsWith("guest:", StringComparison.Ordinal));

    private static AssistantAskResponse ToResponse(Guid id, AssistantExchange exchange) =>
        new(id, exchange.Reply.Content, exchange.Reply.Products.Select(link => link.ProductId).ToArray(), exchange);
}

public sealed record AssistantAskRequest(Guid ConversationId, Guid RequestId,
    [param: Required, MinLength(1), MaxLength(4000)] string UserMessage);

public sealed record AssistantAskResponse(Guid ConversationId, string Answer, IReadOnlyList<Guid> ReferencedProductIds,
    AssistantExchange Exchange);
