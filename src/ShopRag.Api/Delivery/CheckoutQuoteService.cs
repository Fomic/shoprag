using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ShopRag.Application.Store;

namespace ShopRag.Api.Delivery;

public sealed class CheckoutQuoteService(
    IStoreService orders,
    NovaPoshtaClient novaPoshta,
    NovaPoshtaLocationDirectory directory,
    IDataProtectionProvider dataProtection,
    IConfiguration configuration,
    ILogger<CheckoutQuoteService> logger)
{
    private readonly ITimeLimitedDataProtector _protector = dataProtection.CreateProtector("ShopRag.CheckoutQuote.v1").ToTimeLimitedDataProtector();

    public async Task<CheckoutQuote> CreateAsync(Guid customerId, QuoteDestination destination, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(destination.CityRef, out var settlement) || !Guid.TryParse(destination.WarehouseRef, out var warehouseId)
            || destination.WarehouseNumber?.Length > 100)
            throw new ArgumentException("Select a valid Nova Poshta delivery point.");
        var cart = await orders.GetCartAsync(customerId, cancellationToken);
        if (cart.Items.Count == 0 || cart.Items.Any(item => item.Quantity > item.StockQuantity))
            throw new StoreConflictException("Review the available quantities in your cart.");

        var reference = warehouseId.ToString();
        var warehouse = novaPoshta.FindCachedWarehouse(reference)
            ?? directory.GetSnapshot().Warehouses.FirstOrDefault(point => Matches(point.Ref, reference));
        if (warehouse is null && !string.IsNullOrWhiteSpace(destination.WarehouseNumber))
        {
            var choices = await novaPoshta.SearchWarehousesAsync(settlement.ToString(), destination.WarehouseNumber, 1, cancellationToken);
            warehouse = choices.FirstOrDefault(point => Matches(point.Ref, reference));
        }
        if (warehouse is null)
        {
            var firstPage = await novaPoshta.SearchWarehousesAsync(settlement.ToString(), null, 1, cancellationToken);
            warehouse = firstPage.FirstOrDefault(point => Matches(point.Ref, reference));
        }
        if (warehouse is null || !Matches(warehouse.SettlementRef, settlement.ToString()) || string.IsNullOrWhiteSpace(warehouse.CityDescription))
            throw new ArgumentException("This Nova Poshta delivery point could not be verified. Select it again.");

        var delivery = await EstimateAsync(warehouse, cart.Total, cancellationToken);
        var percentage = configuration.GetValue("NovaPoshta:CashOnDeliveryFeePercent", 2m);
        var fixedFee = configuration.GetValue("NovaPoshta:CashOnDeliveryFeeFixed", 20m);
        var fee = delivery.CashOnDeliveryFee ?? decimal.Round(cart.Total * percentage / 100 + fixedFee, 2, MidpointRounding.AwayFromZero);
        var acceptance = new CheckoutAcceptance(cart.Items.Select(item => new CheckoutLine(item.ProductId, item.Quantity, item.UnitPrice)).ToArray(),
            delivery.DeliveryCost, fee);
        var payload = new QuotePayload(customerId, settlement, warehouseId, warehouse.CityDescription, warehouse.Name, acceptance);
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(15);
        var token = _protector.Protect(JsonSerializer.Serialize(payload), expiresAt);
        return new CheckoutQuote(cart.Total, delivery.DeliveryCost, fee,
            delivery.DeliveryCost.HasValue ? cart.Total + delivery.DeliveryCost.Value + fee : null, acceptance.Lines, token, expiresAt);
    }

    public (CheckoutDetails Details, CheckoutAcceptance Acceptance) Accept(Guid customerId, CheckoutDetails details)
    {
        QuotePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<QuotePayload>(_protector.Unprotect(details.QuoteToken!));
        }
        catch (CryptographicException)
        {
            throw new StoreConflictException("The checkout estimate has expired. Refresh it before placing the order.");
        }
        if (payload is null || payload.CustomerId != customerId ||
            !Matches(details.NovaPoshtaCityRef, payload.SettlementRef.ToString()) ||
            !Matches(details.NovaPoshtaWarehouseRef, payload.WarehouseRef.ToString()))
            throw new StoreConflictException("The checkout estimate no longer matches the selected delivery point.");

        return (details with
        {
            NovaPoshtaCityName = payload.CityName,
            NovaPoshtaCityRef = payload.SettlementRef.ToString(),
            NovaPoshtaWarehouseName = payload.WarehouseName,
            NovaPoshtaWarehouseRef = payload.WarehouseRef.ToString(),
            ShippingAddress = $"Нова пошта · {payload.CityName} · {payload.WarehouseName}"
        }, payload.Acceptance);
    }

    private async Task<NovaPoshtaPrice> EstimateAsync(NovaPoshtaWarehouse point, decimal goodsTotal, CancellationToken cancellationToken)
    {
        var weight = configuration.GetValue<decimal?>("NovaPoshta:ParcelWeightKg");
        if (!Guid.TryParse(point.CityRef, out var recipient) || weight is not > 0)
            return new NovaPoshtaPrice(null, null);

        var isPostomat = point.TypeOfWarehouse?.ToLowerInvariant() is "f9316480-5f2d-425d-bc2c-ac7cd29decf0" or "95dc212d-479c-4ffb-a8ab-8c1b9073d0bc";
        using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        request.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            if (!Guid.TryParse(configuration["NovaPoshta:SenderCityRef"], out var sender))
            {
                var senderName = configuration["NovaPoshta:SenderCityName"]?.Trim();
                if (string.IsNullOrEmpty(senderName)) return new NovaPoshtaPrice(null, null);
                var cities = await novaPoshta.SearchCitiesAsync(senderName, request.Token);
                var exact = cities.Where(city => Matches(city.Name, senderName)).ToArray();
                var urban = exact.Where(city => city.FullName.StartsWith("м. ", StringComparison.OrdinalIgnoreCase)).ToArray();
                var references = (urban.Length > 0 ? urban : exact).Select(city => city.DeliveryCityRef)
                    .Where(reference => !string.IsNullOrWhiteSpace(reference)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (references.Length != 1 || !Guid.TryParse(references[0], out sender)) return new NovaPoshtaPrice(null, null);
            }
            return await novaPoshta.GetDeliveryPriceAsync(sender, recipient, weight.Value,
                configuration.GetValue<decimal?>("NovaPoshta:ParcelVolumeM3"), goodsTotal, isPostomat, request.Token);
        }
        catch (Exception exception) when ((exception is HttpRequestException or OperationCanceledException or InvalidOperationException)
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Nova Poshta did not provide a checkout delivery estimate ({ErrorType}).", exception.GetType().Name);
            return new NovaPoshtaPrice(null, null);
        }
    }

    private static bool Matches(string? left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record QuotePayload(Guid CustomerId, Guid SettlementRef, Guid WarehouseRef, string CityName,
        string WarehouseName, CheckoutAcceptance Acceptance);
}

public sealed record QuoteDestination(string CityRef, string WarehouseRef, string? WarehouseNumber = null);
public sealed record CheckoutQuote(decimal GoodsTotal, decimal? DeliveryCost, decimal CashOnDeliveryFee,
    decimal? EstimatedTotal, IReadOnlyList<CheckoutLine> Lines, string Token, DateTimeOffset ExpiresAt);
