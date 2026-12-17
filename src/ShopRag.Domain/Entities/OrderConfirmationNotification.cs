namespace ShopRag.Domain.Entities;

public sealed class OrderConfirmationNotification : IOrderEmailNotification
{
    private OrderConfirmationNotification() { }

    public OrderConfirmationNotification(Guid orderId, bool includeGuestLink, DateTimeOffset availableAt)
    {
        OrderId = orderId;
        IncludeGuestLink = includeGuestLink;
        AvailableAt = availableAt;
    }

    public Guid OrderId { get; private set; }
    public bool IncludeGuestLink { get; private set; }
    public DateTimeOffset AvailableAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public int Attempts { get; private set; }
    public Order Order { get; private set; } = null!;
}
