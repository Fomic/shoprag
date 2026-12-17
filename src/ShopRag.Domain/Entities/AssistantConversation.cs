namespace ShopRag.Domain.Entities;

public sealed class AssistantConversation
{
    public Guid Id { get; private set; }
    public string OwnerKey { get; private set; } = string.Empty;
    public Guid? ActiveReservationId { get; private set; }
    public DateTimeOffset? ActiveRequestUntil { get; private set; }
}
