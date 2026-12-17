namespace ShopRag.Domain.Entities;

public enum OrderStatus { Confirmed, Processing, Shipped, Delivered, Cancelled }

/// <summary>A completed customer order.</summary>
public sealed class Order
{
    public const string NovaPoshtaCashOnDelivery = "NovaPoshtaCashOnDelivery";
    private readonly List<OrderItem> _items = [];
    private readonly List<OrderStatusHistory> _statusHistory = [];
    private Order() { }
    public Order(Guid customerId, string recipientName, string email, string phone, string shippingAddress,
        string? novaPoshtaCityRef = null, string? novaPoshtaCityName = null,
        string? novaPoshtaWarehouseRef = null, string? novaPoshtaWarehouseName = null)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID is required.", nameof(customerId));
        Id = Guid.NewGuid(); CustomerId = customerId; CreatedAt = DateTimeOffset.UtcNow;
        RecipientName = Required(recipientName, nameof(recipientName));
        Email = Required(email, nameof(email));
        Phone = Required(phone, nameof(phone));
        ShippingAddress = Required(shippingAddress, nameof(shippingAddress));
        SetNovaPoshtaDestination(novaPoshtaCityRef, novaPoshtaCityName, novaPoshtaWarehouseRef, novaPoshtaWarehouseName);
        _statusHistory.Add(new OrderStatusHistory(Id, Status, CreatedAt, sequence: 1));
    }
    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public OrderStatus Status { get; private set; } = OrderStatus.Confirmed;
    /// <summary>Gets whether the order can still be cancelled before shipment.</summary>
    public bool CanBeCancelled => Status is OrderStatus.Confirmed or OrderStatus.Processing;
    public string RecipientName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string ShippingAddress { get; private set; } = string.Empty;
    public string? NovaPoshtaCityRef { get; private set; }
    public string? NovaPoshtaCityName { get; private set; }
    public string? NovaPoshtaWarehouseRef { get; private set; }
    public string? NovaPoshtaWarehouseName { get; private set; }
    public string? PaymentMethod { get; private set; }
    public decimal? DeliveryCost { get; private set; }
    public decimal? CashOnDeliveryFee { get; private set; }
    /// <summary>Gets the carrier assigned to this order, when shipped.</summary>
    public string? CarrierName { get; private set; }
    /// <summary>Gets the carrier's shipment tracking number.</summary>
    public string? TrackingNumber { get; private set; }
    /// <summary>Gets the carrier's HTTPS tracking page, when available.</summary>
    public string? TrackingUrl { get; private set; }
    public decimal Total => _items.Sum(item => item.LineTotal);
    public Customer? Customer { get; private set; }
    public IReadOnlyCollection<OrderItem> Items => _items.AsReadOnly();
    public IReadOnlyCollection<OrderStatusHistory> StatusHistory => _statusHistory.AsReadOnly();
    public ICollection<ProductReview> Reviews { get; private set; } = new List<ProductReview>();

    private static string Required(string value, string parameterName) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Value is required.", parameterName) : value.Trim();

    public void SetCashOnDelivery(decimal? deliveryCost, decimal cashOnDeliveryFee)
    {
        if (NovaPoshtaWarehouseRef is null) throw new InvalidOperationException("A Nova Poshta delivery point is required.");
        if (deliveryCost < 0 || cashOnDeliveryFee < 0) throw new ArgumentOutOfRangeException(nameof(deliveryCost));
        PaymentMethod = NovaPoshtaCashOnDelivery;
        DeliveryCost = deliveryCost;
        CashOnDeliveryFee = cashOnDeliveryFee;
    }

    private void SetNovaPoshtaDestination(string? cityRef, string? cityName, string? warehouseRef, string? warehouseName)
    {
        if (cityRef is null && cityName is null && warehouseRef is null && warehouseName is null) return;
        NovaPoshtaCityRef = Required(cityRef ?? string.Empty, nameof(cityRef));
        NovaPoshtaCityName = Required(cityName ?? string.Empty, nameof(cityName));
        NovaPoshtaWarehouseRef = Required(warehouseRef ?? string.Empty, nameof(warehouseRef));
        NovaPoshtaWarehouseName = Required(warehouseName ?? string.Empty, nameof(warehouseName));
        if (!Guid.TryParse(NovaPoshtaCityRef, out _) || !Guid.TryParse(NovaPoshtaWarehouseRef, out _))
            throw new ArgumentException("Nova Poshta references must be valid IDs.");
    }

    public void SetStatus(OrderStatus status)
    {
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        if (status == Status) return;

        var canTransition = Status switch
        {
            OrderStatus.Confirmed => status is OrderStatus.Processing or OrderStatus.Cancelled,
            OrderStatus.Processing => status is OrderStatus.Shipped or OrderStatus.Cancelled,
            OrderStatus.Shipped => status is OrderStatus.Delivered,
            OrderStatus.Delivered or OrderStatus.Cancelled => false,
            _ => false
        };

        if (!canTransition)
            throw new InvalidOperationException($"Order status cannot transition from {Status} to {status}.");

        Status = status;
        _statusHistory.Add(new OrderStatusHistory(Id, status, DateTimeOffset.UtcNow, _statusHistory.Count + 1));
    }

    /// <summary>Sets carrier tracking details for an order that has shipped.</summary>
    public void SetTrackingDetails(string carrierName, string trackingNumber, string? trackingUrl)
    {
        if (Status is not (OrderStatus.Shipped or OrderStatus.Delivered))
            throw new InvalidOperationException("Tracking details can only be added after shipment.");
        CarrierName = Required(carrierName, nameof(carrierName));
        TrackingNumber = Required(trackingNumber, nameof(trackingNumber));
        if (string.IsNullOrWhiteSpace(trackingUrl))
        {
            TrackingUrl = null;
            return;
        }

        if (!Uri.TryCreate(trackingUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Tracking URL must use HTTPS.", nameof(trackingUrl));
        TrackingUrl = uri.ToString();
    }

    public void AddItem(Product product, int quantity, DateTimeOffset? pricingAt = null)
    {
        ArgumentNullException.ThrowIfNull(product);
        AddItem(product.Id, product.Name, product.PriceAt(pricingAt ?? DateTimeOffset.UtcNow), quantity);
    }

    public void AddItem(Guid productId, string productName, decimal unitPrice, int quantity)
    {
        if (productId == Guid.Empty) throw new ArgumentException("Product ID is required.", nameof(productId));
        if (string.IsNullOrWhiteSpace(productName)) throw new ArgumentException("Product name is required.", nameof(productName));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        _items.Add(new OrderItem(Id, productId, productName, unitPrice, quantity));
    }
}
