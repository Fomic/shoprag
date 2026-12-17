using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace ShopRag.Api.Delivery;

public sealed class NovaPoshtaClient(
    HttpClient httpClient,
    IConfiguration configuration,
    IMemoryCache cache,
    ILogger<NovaPoshtaClient> logger)
{
    private const string DefaultEndpoint = "https://api.novaposhta.ua/v2.0/json/";
    private static readonly JsonSerializerOptions RequestJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = null
    };
    private readonly string _apiKey = configuration["NovaPoshta:ApiKey"] ?? string.Empty;
    private readonly string _endpoint = configuration["NovaPoshta:Endpoint"] ?? DefaultEndpoint;

    public async Task<IReadOnlyList<NovaPoshtaCity>> SearchCitiesAsync(string search, CancellationToken cancellationToken)
    {
        var normalizedSearch = search.Trim();
        var cacheKey = $"novaposhta:cities:{normalizedSearch.ToUpperInvariant()}";
        return await cache.GetOrCreateAsync<IReadOnlyList<NovaPoshtaCity>>(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            using var document = await SendAsync("Address", "searchSettlements", new
            {
                CityName = normalizedSearch,
                Page = "1",
                Limit = "20"
            }, cancellationToken);

            var result = new List<NovaPoshtaCity>();
            foreach (var item in ReadData(document.RootElement))
            {
                if (item.TryGetProperty("Addresses", out var addresses) && addresses.ValueKind == JsonValueKind.Array)
                {
                    foreach (var address in addresses.EnumerateArray())
                        AddCity(result, address);
                }
                else
                {
                    AddCity(result, item);
                }
            }
            return result;
        }) ?? [];
    }

    public async Task<IReadOnlyList<NovaPoshtaWarehouse>> SearchWarehousesAsync(
        string settlementRef, string? search, int page, CancellationToken cancellationToken)
    {
        var normalizedSearch = search?.Trim() ?? string.Empty;
        var cacheKey = $"novaposhta:warehouses:{settlementRef}:{normalizedSearch.ToUpperInvariant()}:{page}";
        return await cache.GetOrCreateAsync<IReadOnlyList<NovaPoshtaWarehouse>>(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var properties = new Dictionary<string, string>
            {
                ["SettlementRef"] = settlementRef,
                ["Page"] = page.ToString(CultureInfo.InvariantCulture),
                ["Limit"] = "100"
            };
            if (!string.IsNullOrWhiteSpace(normalizedSearch)) properties["FindByString"] = normalizedSearch;

            using var document = await SendAsync("AddressGeneral", "getWarehouses", properties, cancellationToken);
            var warehouses = ReadWarehouses(ReadData(document.RootElement));
            foreach (var warehouse in warehouses)
                cache.Set(WarehouseCacheKey(warehouse.Ref), warehouse, TimeSpan.FromMinutes(30));
            return warehouses;
        }) ?? [];
    }

    public NovaPoshtaWarehouse? FindCachedWarehouse(string warehouseRef) =>
        cache.Get<NovaPoshtaWarehouse>(WarehouseCacheKey(warehouseRef));

    public async Task<NovaPoshtaPrice> GetDeliveryPriceAsync(Guid senderCity, Guid recipientCity, decimal weightKg,
        decimal? volumeM3, decimal amount, bool isPostomat, CancellationToken cancellationToken)
    {
        // The calculator accepts whole hryvnias. The order keeps the exact merchandise amount.
        var declaredAmount = decimal.Ceiling(amount).ToString(CultureInfo.InvariantCulture);
        var properties = new Dictionary<string, object>
        {
            ["CitySender"] = senderCity.ToString(),
            ["CityRecipient"] = recipientCity.ToString(),
            ["Weight"] = weightKg.ToString(CultureInfo.InvariantCulture),
            ["ServiceType"] = isPostomat ? "WarehousePostomat" : "WarehouseWarehouse",
            ["CargoType"] = "Cargo",
            ["SeatsAmount"] = "1",
            ["Cost"] = declaredAmount,
            ["RedeliveryCalculate"] = new { CargoType = "Money", Amount = declaredAmount }
        };
        if (volumeM3 is > 0) properties["VolumeGeneral"] = volumeM3.Value.ToString(CultureInfo.InvariantCulture);

        using var document = await SendAsync("InternetDocument", "getDocumentPrice", properties, cancellationToken);
        var row = ReadData(document.RootElement).FirstOrDefault();
        return row.ValueKind == JsonValueKind.Object
            ? new NovaPoshtaPrice(ReadMoney(row, "Cost"), ReadMoney(row, "CostRedelivery"))
            : new NovaPoshtaPrice(null, null);
    }

    private static string WarehouseCacheKey(string warehouseRef) => $"novaposhta:warehouse:{warehouseRef.ToLowerInvariant()}";

    public async Task LoadWarehouseDirectoryAsync(Action<IReadOnlyList<NovaPoshtaWarehouse>> onPageLoaded, CancellationToken cancellationToken)
    {
        const int pageSize = 1000;
        const int maxPages = 1000;
        var knownReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var recordsRead = 0;
        for (var page = 1; page <= maxPages; page++)
        {
            using var document = await GetWarehouseDirectoryPageAsync(page, pageSize, cancellationToken);
            var root = document.RootElement;
            var records = ReadData(root);
            recordsRead += records.Count;
            var results = ReadWarehouses(records);
            var added = results.Where(warehouse => knownReferences.Add(warehouse.Ref)).ToArray();
            if (page > 1 && results.Count > 0 && added.Length == 0)
                throw new InvalidOperationException("Nova Poshta warehouse directory pagination did not advance.");
            if (added.Length > 0) onPageLoaded(added);
            if (page == 1 || page % 10 == 0)
                logger.LogInformation("Loaded Nova Poshta warehouse directory page {Page}; {WarehouseCount} unique locations so far.", page, knownReferences.Count);

            var total = 0;
            var hasTotal = root.TryGetProperty("info", out var info) && info.ValueKind == JsonValueKind.Object
                && int.TryParse(ReadString(info, "totalCount"), NumberStyles.None, CultureInfo.InvariantCulture, out total);
            if (records.Count == 0 || (hasTotal ? recordsRead >= total : records.Count < pageSize))
            {
                logger.LogInformation("Loaded {WarehouseCount} Nova Poshta warehouse locations across {PageCount} pages.", knownReferences.Count, page);
                return;
            }
        }
        throw new InvalidOperationException("Nova Poshta warehouse directory exceeded the supported page count.");
    }

    private async Task<JsonDocument> GetWarehouseDirectoryPageAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        var properties = new
        {
            AllWarehouses = "1",
            Page = page.ToString(CultureInfo.InvariantCulture),
            Limit = pageSize.ToString(CultureInfo.InvariantCulture)
        };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SendAsync("Address", "getWarehouses", properties, cancellationToken);
            }
            catch (HttpRequestException exception) when (attempt < 3 && IsTransient(exception))
            {
                logger.LogWarning(exception, "Retrying Nova Poshta warehouse directory page {Page} after transient failure (attempt {Attempt}).", page, attempt);
                var delay = exception.StatusCode == System.Net.HttpStatusCode.TooManyRequests
                    ? TimeSpan.FromSeconds(5 * attempt)
                    : TimeSpan.FromMilliseconds(500 * attempt);
                await Task.Delay(delay, cancellationToken);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested && attempt < 3)
            {
                logger.LogWarning(exception, "Retrying Nova Poshta warehouse directory page {Page} after timeout (attempt {Attempt}).", page, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), cancellationToken);
            }
        }
    }

    private static bool IsTransient(HttpRequestException exception) => exception.StatusCode is null
        or System.Net.HttpStatusCode.RequestTimeout
        or System.Net.HttpStatusCode.TooManyRequests
        or System.Net.HttpStatusCode.BadGateway
        or System.Net.HttpStatusCode.ServiceUnavailable
        or System.Net.HttpStatusCode.GatewayTimeout;

    private static List<NovaPoshtaWarehouse> ReadWarehouses(IEnumerable<JsonElement> records) => records
        .Select(item => new NovaPoshtaWarehouse(
            ReadString(item, "Ref")!,
            ReadString(item, "Description")!,
            ReadString(item, "ShortAddress"),
            ReadString(item, "Number"),
            ReadNumber(item, "Latitude"),
            ReadNumber(item, "Longitude"),
            ReadString(item, "TypeOfWarehouse"),
            ReadString(item, "CityDescription", "SettlementDescription"),
            ReadString(item, "SettlementRef", "CityRef"),
            ReadString(item, "CityRef")))
        .Where(item => !string.IsNullOrWhiteSpace(item.Ref) && !string.IsNullOrWhiteSpace(item.Name))
        .ToList();

    private async Task<JsonDocument> SendAsync(string model, string method, object properties, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
            throw new InvalidOperationException("Nova Poshta API key is not configured.");

        using var response = await httpClient.PostAsJsonAsync(_endpoint, new
        {
            apiKey = _apiKey,
            modelName = model,
            calledMethod = method,
            methodProperties = properties
        }, RequestJsonOptions, cancellationToken);
        response.EnsureSuccessStatusCode();
        var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        if (document.RootElement.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
        {
            var details = document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array
                ? string.Join("; ", errors.EnumerateArray().Select(error => error.GetString()).Where(error => !string.IsNullOrWhiteSpace(error)))
                : "Nova Poshta rejected the request.";
            document.Dispose();
            var statusCode = details.Contains("too many requests", StringComparison.OrdinalIgnoreCase)
                || details.Contains("to many requests", StringComparison.OrdinalIgnoreCase)
                ? System.Net.HttpStatusCode.TooManyRequests
                : System.Net.HttpStatusCode.BadGateway;
            throw new HttpRequestException(details, null, statusCode);
        }
        return document;
    }

    private static IReadOnlyList<JsonElement> ReadData(JsonElement root)
    {
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return [];
        return data.EnumerateArray().ToArray();
    }

    private static void AddCity(ICollection<NovaPoshtaCity> cities, JsonElement item)
    {
        var reference = ReadString(item, "Ref");
        var name = ReadString(item, "MainDescription", "Description");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(name)) return;
        var fullName = ReadString(item, "Present") ?? name;
        var area = ReadString(item, "Area");
        var region = ReadString(item, "Region");
        cities.Add(new NovaPoshtaCity(reference, name, fullName, area, region, ReadString(item, "DeliveryCity")));
    }

    private static string? ReadString(JsonElement item, params string[] names)
    {
        foreach (var name in names)
        {
            if (!item.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString();
                if (!string.IsNullOrWhiteSpace(text)) return text;
            }
            if (value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) return value.ToString();
        }
        return null;
    }

    private static double? ReadNumber(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value)) return null;
        var parsed = value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetDouble(out var numericValue) ? numericValue : (double?)null,
            JsonValueKind.String when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var stringValue) => stringValue,
            _ => null
        };
        return parsed is { } coordinate && double.IsFinite(coordinate) ? coordinate : null;
    }

    private static decimal? ReadMoney(JsonElement item, string name) =>
        decimal.TryParse(ReadString(item, name), NumberStyles.Number, CultureInfo.InvariantCulture, out var price) && price >= 0
            ? decimal.Round(price, 2, MidpointRounding.AwayFromZero)
            : null;
}

public sealed record NovaPoshtaCity(string Ref, string Name, string FullName, string? Area, string? Region, string? DeliveryCityRef);
public sealed record NovaPoshtaWarehouse(string Ref, string Name, string? ShortAddress, string? Number,
    double? Latitude = null, double? Longitude = null, string? TypeOfWarehouse = null, string? CityDescription = null,
    string? SettlementRef = null, string? CityRef = null);
public sealed record NovaPoshtaPrice(decimal? DeliveryCost, decimal? CashOnDeliveryFee);
