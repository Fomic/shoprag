using ShopRag.Domain.Entities;

namespace ShopRag.UnitTests.Domain;

public sealed class OrderStatusTests
{
    [Fact]
    public void SetStatus_AllowsForwardFulfilmentAndCancellationBeforeShipping()
    {
        var order = NewOrder();

        order.SetStatus(OrderStatus.Processing);
        order.SetStatus(OrderStatus.Shipped);
        order.SetStatus(OrderStatus.Delivered);

        Assert.Equal(OrderStatus.Delivered, order.Status);

        var cancelledOrder = NewOrder();
        cancelledOrder.SetStatus(OrderStatus.Cancelled);
        Assert.Equal(OrderStatus.Cancelled, cancelledOrder.Status);
    }

    [Theory]
    [InlineData(OrderStatus.Confirmed, OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Processing)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Processing)]
    public void SetStatus_RejectsInvalidTransitions(OrderStatus current, OrderStatus next)
    {
        var order = NewOrder();
        if (current == OrderStatus.Delivered)
        {
            order.SetStatus(OrderStatus.Processing);
            order.SetStatus(OrderStatus.Shipped);
            order.SetStatus(OrderStatus.Delivered);
        }
        else if (current != OrderStatus.Confirmed)
        {
            order.SetStatus(current);
        }

        Assert.Throws<InvalidOperationException>(() => order.SetStatus(next));
        Assert.Equal(current, order.Status);
    }

    [Fact]
    public void SetStatus_AllowsIdempotentUpdate()
    {
        var order = NewOrder();
        var historyCount = order.StatusHistory.Count;

        order.SetStatus(OrderStatus.Confirmed);

        Assert.Equal(OrderStatus.Confirmed, order.Status);
        Assert.Equal(historyCount, order.StatusHistory.Count);
    }

    [Fact]
    public void SetStatus_RecordsEachReachedStatusInOrder()
    {
        var order = NewOrder();

        order.SetStatus(OrderStatus.Processing);
        order.SetStatus(OrderStatus.Shipped);

        Assert.Equal(
            new[] { OrderStatus.Confirmed, OrderStatus.Processing, OrderStatus.Shipped },
            order.StatusHistory.Select(entry => entry.Status));
        Assert.Equal(order.StatusHistory.OrderBy(entry => entry.ChangedAt).Select(entry => entry.ChangedAt),
            order.StatusHistory.Select(entry => entry.ChangedAt));
    }

    private static Order NewOrder() =>
        new(Guid.NewGuid(), "Customer", "customer@example.test", "+380501234567", "Address 1");
}
