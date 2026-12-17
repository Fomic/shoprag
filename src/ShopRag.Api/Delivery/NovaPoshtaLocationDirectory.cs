namespace ShopRag.Api.Delivery;

public sealed class NovaPoshtaLocationDirectory(
    NovaPoshtaClient client,
    ILogger<NovaPoshtaLocationDirectory> logger) : BackgroundService
{
    private readonly object _sync = new();
    private IReadOnlyList<NovaPoshtaWarehouse> _locations = [];
    private DateTimeOffset? _refreshedAt;
    private bool _refreshing;
    private bool _failed;

    public NovaPoshtaLocationDirectorySnapshot GetSnapshot()
    {
        lock (_sync)
        {
            var status = _refreshing
                ? _refreshedAt is null ? "loading" : "refreshing"
                : _failed ? "error" : _refreshedAt is null ? "loading" : "ready";
            return new NovaPoshtaLocationDirectorySnapshot(status, _locations, _refreshedAt);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await RefreshAsync(stoppingToken);
            var interval = _failed ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(12);
            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _refreshing = true;
            _failed = false;
        }

        try
        {
            var located = new List<NovaPoshtaWarehouse>();
            await client.LoadWarehouseDirectoryAsync(page =>
            {
                located.AddRange(page.Where(location => location.Latitude is >= -90 and <= 90
                    && location.Longitude is >= -180 and <= 180
                    && !string.IsNullOrWhiteSpace(location.SettlementRef)
                    && !string.IsNullOrWhiteSpace(location.CityDescription)));
                lock (_sync)
                {
                    if (_refreshedAt is null && located.Count > _locations.Count)
                        _locations = located.ToArray();
                }
            }, cancellationToken);

            lock (_sync)
            {
                _failed = located.Count == 0;
                if (!_failed)
                {
                    _locations = located.ToArray();
                    _refreshedAt = DateTimeOffset.UtcNow;
                }
            }
            if (located.Count > 0)
                logger.LogInformation("Loaded {LocationCount} Nova Poshta locations with coordinates.", located.Count);
            else
                logger.LogWarning("Nova Poshta returned no mappable locations.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not refresh the Nova Poshta location directory.");
            lock (_sync)
            {
                _failed = true;
            }
        }
        finally
        {
            lock (_sync) _refreshing = false;
        }
    }
}

public sealed record NovaPoshtaLocationDirectorySnapshot(
    string Status,
    IReadOnlyList<NovaPoshtaWarehouse> Warehouses,
    DateTimeOffset? RefreshedAt);
