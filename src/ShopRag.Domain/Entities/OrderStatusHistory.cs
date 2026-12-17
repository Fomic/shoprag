namespace ShopRag.Domain.Entities;

/// <summary>Records a status reached by an order and when it changed.</summary>
public sealed class OrderStatusHistory
{
    private OrderStatusHistory() { }

    internal OrderStatusHistory(Guid orderId, OrderStatus status, DateTimeOffset changedAt, int sequence)
    {
        if (orderId == Guid.Empty) throw new ArgumentException("Order ID is required.", nameof(orderId));
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        if (sequence < 1) throw new ArgumentOutOfRangeException(nameof(sequence));
        Id = Guid.NewGuid();
        OrderId = orderId;
        Status = status;
        ChangedAt = changedAt;
        Sequence = sequence;
    }

    /// <summary>Gets the history record identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the order identifier.</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Gets the status reached by the order.</summary>
    public OrderStatus Status { get; private set; }

    /// <summary>Gets the UTC timestamp at which the order reached this status.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>Gets the one-based position of this status event within the order history.</summary>
    public int Sequence { get; private set; }

    /// <summary>Gets the associated order.</summary>
    public Order? Order { get; private set; }
}
