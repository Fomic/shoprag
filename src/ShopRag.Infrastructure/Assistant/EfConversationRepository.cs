using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Assistant;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Infrastructure.Assistant;

/// <summary>Persists chat history and coordinates one active generation per conversation.</summary>
public sealed class EfConversationRepository(ShopDbContext dbContext) : IConversationRepository
{
    private static readonly JsonSerializerOptions LinkJsonOptions = new(JsonSerializerDefaults.Web);

    public Task<Guid?> FindCurrentAsync(string ownerKey, CancellationToken cancellationToken) =>
        dbContext.AssistantConversations.Where(chat => chat.OwnerKey == ownerKey)
            .Select(chat => (Guid?)chat.Id).SingleOrDefaultAsync(cancellationToken);

    public async Task<Guid> OpenAsync(string ownerKey, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var inserted = await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AssistantConversations" ("Id", "OwnerKey") VALUES ({id}, {ownerKey})
            ON CONFLICT ("OwnerKey") DO NOTHING
            """, cancellationToken);
        return inserted == 1 ? id : await FindCurrentAsync(ownerKey, cancellationToken)
            ?? throw new StoreConflictException("The conversation changed. Open the chat again.");
    }

    public Task DeleteAsync(string ownerKey, Guid conversationId, CancellationToken cancellationToken) =>
        dbContext.AssistantConversations.Where(chat => chat.Id == conversationId && chat.OwnerKey == ownerKey)
            .ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<ConversationTurn>> GetRecentMessagesAsync(Guid conversationId, int count, CancellationToken cancellationToken)
    {
        if (count <= 0) return [];
        var recent = await dbContext.ConversationMessages.AsNoTracking()
            .Where(message => message.ConversationId == conversationId)
            .OrderByDescending(message => message.CreatedAt).ThenByDescending(message => message.Id)
            .Take(count).ToListAsync(cancellationToken);
        recent.Reverse();
        return recent.Select(ToTurn).ToArray();
    }

    public async Task<AssistantExchange?> FindExchangeAsync(Guid conversationId, Guid requestId, CancellationToken cancellationToken)
    {
        var messages = await dbContext.ConversationMessages.AsNoTracking()
            .Where(message => message.ConversationId == conversationId && message.RequestId == requestId)
            .ToListAsync(cancellationToken);
        var question = messages.SingleOrDefault(message => message.Role == "user");
        var reply = messages.SingleOrDefault(message => message.Role == "assistant");
        return question is null || reply is null ? null : new AssistantExchange(ToTurn(question), ToTurn(reply));
    }

    public async Task<bool> TryStartAsync(Guid conversationId, Guid reservationId, DateTimeOffset until, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await dbContext.AssistantConversations
            .Where(chat => chat.Id == conversationId && (chat.ActiveReservationId == null || chat.ActiveRequestUntil < now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(chat => chat.ActiveReservationId, reservationId)
                .SetProperty(chat => chat.ActiveRequestUntil, until), cancellationToken) == 1;
    }

    public Task ReleaseAsync(Guid conversationId, Guid reservationId, CancellationToken cancellationToken) =>
        ReleaseReservationAsync(conversationId, reservationId, cancellationToken);

    public async Task<AssistantExchange?> SaveExchangeAsync(Guid conversationId, Guid reservationId, Guid requestId,
        string userMessage, AssistantReply reply, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        // The update holds the conversation row until commit, so a competing deletion either wins first
        // or waits for the messages to be inserted and removes them through the foreign key.
        if (await ReleaseReservationAsync(conversationId, reservationId, cancellationToken) == 0) return null;

        var timestamp = DateTimeOffset.UtcNow;
        var question = new ConversationMessage(conversationId, requestId, "user", userMessage, timestamp);
        var answer = new ConversationMessage(conversationId, requestId, "assistant", reply.Content, timestamp.AddMicroseconds(1),
            reply.Products.Count == 0 ? null : JsonSerializer.Serialize(reply.Products, LinkJsonOptions));
        dbContext.ConversationMessages.AddRange(question, answer);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AssistantExchange(ToTurn(question), ToTurn(answer));
    }

    private Task<int> ReleaseReservationAsync(Guid conversationId, Guid reservationId, CancellationToken cancellationToken) =>
        dbContext.AssistantConversations.Where(chat => chat.Id == conversationId && chat.ActiveReservationId == reservationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(chat => chat.ActiveReservationId, (Guid?)null)
                .SetProperty(chat => chat.ActiveRequestUntil, (DateTimeOffset?)null), cancellationToken);

    private static ConversationTurn ToTurn(ConversationMessage message) =>
        new(message.Id, message.Role, message.Role == "assistant" ? AssistantReplyText.RemoveInternalIds(message.Content) : message.Content,
            message.CreatedAt, message.ProductLinksJson is { } json
            ? JsonSerializer.Deserialize<AssistantProductLink[]>(json, LinkJsonOptions) ?? []
            : []);
}
