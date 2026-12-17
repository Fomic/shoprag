namespace ShopRag.Domain.Entities;

public interface IOrderEmailNotification
{
    Guid OrderId { get; }
    Order Order { get; }
    bool IncludeGuestLink { get; }
    DateTimeOffset AvailableAt { get; }
    DateTimeOffset? SentAt { get; }
    int Attempts { get; }
}
