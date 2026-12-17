using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using ShopRag.Application.Store;
using ShopRag.Domain.Entities;

namespace ShopRag.Api.Authentication;

public sealed class OrderAccess(IDataProtectionProvider provider)
{
    private readonly ITimeLimitedDataProtector _protector = provider.CreateProtector("ShopRag.GuestOrder.v1").ToTimeLimitedDataProtector();

    public static Guid CustomerId(ClaimsPrincipal user, Guid guestId)
    {
        if (user.Identity?.IsAuthenticated != true) return guestId;
        return Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("Authenticated session has no customer ID.");
    }

    public string CreateGuestToken(Guid orderId, Guid customerId) =>
        _protector.Protect($"{orderId:N}:{customerId:N}", TimeSpan.FromDays(90));

    public async Task<OrderDto> GetOrderAsync(IStoreService orders, ClaimsPrincipal user, Guid guestId, Guid orderId, string? token,
        CancellationToken cancellationToken)
    {
        var order = await orders.GetOrderAsync(Resolve(user, guestId, orderId, token), orderId, cancellationToken);
        if (user.Identity?.IsAuthenticated != true && string.IsNullOrWhiteSpace(token) &&
            order.PaymentMethod == Order.NovaPoshtaCashOnDelivery)
            throw new StoreNotFoundException("Order was not found.");
        return order;
    }

    private Guid Resolve(ClaimsPrincipal user, Guid guestId, Guid orderId, string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return CustomerId(user, guestId);
        try
        {
            var value = _protector.Unprotect(token).Split(':');
            if (value.Length == 2 && Guid.TryParseExact(value[0], "N", out var tokenOrderId) && tokenOrderId == orderId
                && Guid.TryParseExact(value[1], "N", out var tokenCustomerId))
                return tokenCustomerId;
        }
        catch (CryptographicException)
        {
            // Report invalid and expired links with the same response as unknown orders.
        }
        throw new StoreNotFoundException("Order was not found.");
    }
}
