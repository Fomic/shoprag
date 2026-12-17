namespace ShopRag.Domain.Entities;

public sealed class OrderTrackingNotification : IOrderEmailNotification
{
    private OrderTrackingNotification() { }

    public OrderTrackingNotification(Guid orderId, string trackingNumber, bool includeGuestLink, DateTimeOffset availableAt)
    {
        OrderId = orderId;
        TrackingNumber = trackingNumber;
        IncludeGuestLink = includeGuestLink;
        AvailableAt = availableAt;
    }

    public Guid OrderId { get; private set; }
    public string TrackingNumber { get; private set; } = string.Empty;
    public bool IncludeGuestLink { get; private set; }
    public DateTimeOffset AvailableAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public int Attempts { get; private set; }
    public Order Order { get; private set; } = null!;
}
