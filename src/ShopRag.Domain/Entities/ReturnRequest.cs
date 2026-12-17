namespace ShopRag.Domain.Entities;

public enum ReturnRequestStatus { Pending, Approved, Rejected }

public sealed class ReturnRequest
{
    private readonly List<ReturnRequestItem> _items = [];
    private ReturnRequest() { }

    public ReturnRequest(Guid orderId, string reason, DateTimeOffset createdAt, IEnumerable<(Guid ProductId, string ProductName, int Quantity)> items)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        Reason = reason;
        CreatedAt = createdAt;
        foreach (var item in items)
            _items.Add(new ReturnRequestItem(Id, item.ProductId, item.ProductName, item.Quantity));
    }

    public Guid Id { get; private set; }
    public Guid OrderId { get; private set; }
    public Order Order { get; private set; } = null!;
    public string Reason { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? ReviewNote { get; private set; }
    public ReturnRequestStatus Status { get; private set; }
    public IReadOnlyCollection<ReturnRequestItem> Items => _items.AsReadOnly();

    public void Review(ReturnRequestStatus status, string note, DateTimeOffset reviewedAt)
    {
        if (Status != ReturnRequestStatus.Pending || status is not (ReturnRequestStatus.Approved or ReturnRequestStatus.Rejected))
            throw new InvalidOperationException("Only a pending request can be reviewed.");
        Status = status;
        ReviewNote = note;
        ReviewedAt = reviewedAt;
    }
}

public sealed class ReturnRequestItem
{
    private ReturnRequestItem() { }

    internal ReturnRequestItem(Guid returnRequestId, Guid productId, string productName, int quantity)
    {
        ReturnRequestId = returnRequestId;
        ProductId = productId;
        ProductName = productName;
        Quantity = quantity;
    }

    public Guid ReturnRequestId { get; private set; }
    public Guid ProductId { get; private set; }
    public string ProductName { get; private set; } = "";
    public int Quantity { get; private set; }
}
