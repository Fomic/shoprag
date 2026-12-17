namespace ShopRag.Domain.Entities;

/// <summary>A user or assistant message belonging to a conversation.</summary>
public sealed class ConversationMessage
{
    private ConversationMessage() { }

    public ConversationMessage(Guid conversationId, Guid requestId, string role, string content, DateTimeOffset createdAt,
        string? productLinksJson = null)
    {
        if (conversationId == Guid.Empty) throw new ArgumentException("Conversation ID is required.", nameof(conversationId));
        if (requestId == Guid.Empty) throw new ArgumentException("Request ID is required.", nameof(requestId));
        if (role is not ("user" or "assistant")) throw new ArgumentException("Role must be user or assistant.", nameof(role));
        if (string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Message content is required.", nameof(content));
        Id = Guid.NewGuid();
        ConversationId = conversationId;
        RequestId = requestId;
        Role = role;
        Content = content.Trim();
        CreatedAt = createdAt;
        ProductLinksJson = productLinksJson;
    }

    public Guid Id { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid? RequestId { get; private set; }
    public string Role { get; private set; } = string.Empty;
    public string Content { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
    public string? ProductLinksJson { get; private set; }
}
