using ShopRag.Domain.Entities;

namespace ShopRag.Application.Assistant;

/// <summary>A completed assistant response and its catalog references.</summary>
public sealed record AssistantAnswer(string Answer, IReadOnlyList<Guid> ReferencedProductIds);

public sealed record AssistantProductLink(Guid ProductId, string Name);

public sealed record ConversationTurn(Guid Id, string Role, string Content, DateTimeOffset CreatedAt,
    IReadOnlyList<AssistantProductLink> Products);

public sealed record AssistantExchange(ConversationTurn Question, ConversationTurn Reply);

public sealed record AssistantHistory(Guid? ConversationId, IReadOnlyList<ConversationTurn> Messages, bool IsGuest);

public sealed record AssistantReply(string Content, IReadOnlyList<AssistantProductLink> Products);

/// <summary>Reads and writes conversation history.</summary>
public interface IConversationRepository
{
    Task<Guid?> FindCurrentAsync(string ownerKey, CancellationToken cancellationToken);
    Task<Guid> OpenAsync(string ownerKey, CancellationToken cancellationToken);
    Task DeleteAsync(string ownerKey, Guid conversationId, CancellationToken cancellationToken);

    /// <summary>Gets up to the most recent messages in chronological order.</summary>
    Task<IReadOnlyList<ConversationTurn>> GetRecentMessagesAsync(Guid conversationId, int count, CancellationToken cancellationToken);

    Task<AssistantExchange?> FindExchangeAsync(Guid conversationId, Guid requestId, CancellationToken cancellationToken);
    Task<bool> TryStartAsync(Guid conversationId, Guid reservationId, DateTimeOffset until, CancellationToken cancellationToken);
    Task ReleaseAsync(Guid conversationId, Guid reservationId, CancellationToken cancellationToken);

    /// <summary>Saves the exchange if the conversation still holds this request's reservation.</summary>
    Task<AssistantExchange?> SaveExchangeAsync(Guid conversationId, Guid reservationId, Guid requestId, string userMessage, AssistantReply reply,
        CancellationToken cancellationToken);
}

/// <summary>Loads the current catalog records selected by retrieval.</summary>
public interface IAssistantCatalog
{
    Task<IReadOnlyList<Product>> GetProductsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<AssistantCatalogIdentity>> FindIdentitiesAsync(string[] terms, CancellationToken cancellationToken);
    Task<IReadOnlyList<Product>> GetProductsOfTypeAsync(string typeName, CancellationToken cancellationToken);
}

public sealed record AssistantCatalogIdentity(Guid Id, string Sku, string Name, string? Brand, string? ProductType = null);

/// <summary>Answers catalog questions using retrieved products and conversation context.</summary>
public interface IAssistantService
{
    /// <summary>Returns a grounded answer and references to retrieved products.</summary>
    Task<AssistantReply> AskAsync(Guid conversationId, string userMessage, CancellationToken cancellationToken = default);
}

/// <summary>Controls product retrieval and the amount of conversation history.</summary>
public sealed class AssistantOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Assistant";
    /// <summary>Number of products included in retrieval context.</summary>
    public int RetrievalTopK { get; set; } = 5;
    /// <summary>Number of prior messages included in the prompt.</summary>
    public int HistoryMessageCount { get; set; } = 10;
    public int HistoryUtf8ByteLimit { get; set; } = 8000;
    public int MaxOutputTokens { get; set; } = 1600;
    /// <summary>Search engine used for grounding.</summary>
    public string SearchEngine { get; set; } = "semantic";
}
