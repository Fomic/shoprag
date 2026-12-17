using System.Globalization;
using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShopRag.Api.Authentication;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Api.Notifications;

public sealed class OrderEmailOptions
{
    public string? Mode { get; set; }
    public string? PublicStoreUrl { get; set; }
    public string? From { get; set; }
    public string? PickupDirectory { get; set; }
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? SendPulseApiKey { get; set; }
}

public sealed class OrderEmailWorker(IServiceScopeFactory scopeFactory, OrderAccess access, IOptions<OrderEmailOptions> options,
    IHostEnvironment environment, IHttpClientFactory httpClientFactory, ILogger<OrderEmailWorker> logger) : BackgroundService
{
    private static readonly CultureInfo Ukrainian = CultureInfo.GetCultureInfo("uk-UA");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Mode)) return;
        var deliveryConfigured = settings.Mode switch
        {
            "Pickup" => environment.IsDevelopment() && Path.IsPathFullyQualified(settings.PickupDirectory ?? ""),
            "Smtp" => !string.IsNullOrWhiteSpace(settings.Host) && settings.Port is >= 1 and <= 65535,
            "SendPulse" => !string.IsNullOrWhiteSpace(settings.SendPulseApiKey),
            _ => false
        };
        if (!MailAddress.TryCreate(settings.From, out var sender) ||
            !Uri.TryCreate(settings.PublicStoreUrl?.TrimEnd('/') + "/", UriKind.Absolute, out var storeUrl) ||
            (storeUrl.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && storeUrl.Scheme == Uri.UriSchemeHttp && storeUrl.IsLoopback)) ||
            !string.IsNullOrEmpty(storeUrl.Query) || !string.IsNullOrEmpty(storeUrl.Fragment) || !string.IsNullOrEmpty(storeUrl.UserInfo) ||
            !deliveryConfigured)
        {
            logger.LogError("Order email is configured incorrectly. Pending notifications are retained.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
                await SendPendingAsync(db, db.OrderConfirmationNotifications.Include(item => item.Order).ThenInclude(order => order.Items),
                    job => row => row.OrderId == job.OrderId, ComposeConfirmation, settings, sender, storeUrl, stoppingToken);
                await SendPendingAsync(db, db.OrderTrackingNotifications.Include(item => item.Order)
                        .Where(item => item.TrackingNumber == item.Order.TrackingNumber),
                    job => row => row.OrderId == job.OrderId && row.TrackingNumber == job.TrackingNumber,
                    ComposeTracking, settings, sender, storeUrl, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning("Could not process the order email queue ({ErrorType}).", exception.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SendPendingAsync<T>(ShopDbContext db, IQueryable<T> eligible, Func<T, Expression<Func<T, bool>>> identify,
        Func<T, Uri, (string Subject, string Body)> compose, OrderEmailOptions settings, MailAddress sender, Uri storeUrl,
        CancellationToken cancellationToken) where T : class, IOrderEmailNotification
    {
        var now = DateTimeOffset.UtcNow;
        var pending = eligible.Where(item => item.SentAt == null);
        var notifications = await pending.AsNoTracking().Where(item => item.AvailableAt <= now)
            .OrderBy(item => item.AvailableAt)
            .Take(10).ToListAsync(cancellationToken);
        foreach (var notification in notifications)
        {
            var claimUntil = DateTimeOffset.UtcNow.AddMinutes(2);
            var attempts = notification.Attempts;
            var match = identify(notification);
            var itemQuery = pending.Where(match);
            var claimed = await itemQuery.Where(item => item.AvailableAt <= now && item.Attempts == attempts)
                .ExecuteUpdateAsync(update => update.SetProperty(item => item.AvailableAt, claimUntil)
                    .SetProperty(item => item.Attempts, item => item.Attempts + 1), cancellationToken);
            if (claimed == 0) continue;
            var lease = db.Set<T>().Where(match).Where(item => item.SentAt == null && item.Attempts == attempts + 1);
            try
            {
                using var sendTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                sendTimeout.CancelAfter(TimeSpan.FromSeconds(25));
                var message = compose(notification, CreateOrderUrl(storeUrl, notification));
                await SendAsync(settings, sender, notification.Order.Email, message.Subject, message.Body, sendTimeout.Token);
                await lease.ExecuteUpdateAsync(update => update.SetProperty(item => item.SentAt, (DateTimeOffset?)DateTimeOffset.UtcNow), cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Email for order {OrderId} was not sent ({ErrorType}).", notification.OrderId, exception.GetType().Name);
                var retryAt = DateTimeOffset.UtcNow.AddMinutes(Math.Min(30, (attempts + 1) * 2d));
                await lease.ExecuteUpdateAsync(update => update.SetProperty(item => item.AvailableAt, retryAt), cancellationToken);
            }
        }
    }

    private Uri CreateOrderUrl(Uri storeUrl, IOrderEmailNotification notification)
    {
        var order = notification.Order;
        var orderUrl = new Uri(storeUrl, $"orders/{order.Id}");
        return notification.IncludeGuestLink
            ? new UriBuilder(orderUrl) { Fragment = $"access={Uri.EscapeDataString(access.CreateGuestToken(order.Id, order.CustomerId))}" }.Uri
            : orderUrl;
    }

    private static (string Subject, string Body) ComposeConfirmation(OrderConfirmationNotification notification, Uri orderUrl)
    {
        var order = notification.Order;
        var body = new StringBuilder().AppendLine($"Вітаємо, {order.RecipientName}!")
            .AppendLine($"Крамниця отримала замовлення № {order.Id}.").AppendLine();
        foreach (var item in order.Items)
            body.AppendLine($"{item.ProductName} × {item.Quantity} — {item.LineTotal.ToString("C", Ukrainian)}");
        body.AppendLine($"Товари: {order.Total.ToString("C", Ukrainian)}").AppendLine($"Отримання: {order.ShippingAddress}");
        if (order.PaymentMethod == Order.NovaPoshtaCashOnDelivery)
        {
            body.AppendLine("Оплата: післяплата при отриманні Новою поштою.");
            body.AppendLine($"Доставка: {(order.DeliveryCost is { } delivery ? $"орієнтовно {delivery.ToString("C", Ukrainian)}" : "за тарифом перевізника")}.");
            body.AppendLine($"Орієнтовна комісія післяплати: {order.CashOnDeliveryFee?.ToString("C", Ukrainian)}.");
        }
        body.AppendLine().AppendLine("Переглянути замовлення:").AppendLine(orderUrl.AbsoluteUri);
        return ($"Підтвердження замовлення № {order.Id}", body.ToString());
    }

    private static (string Subject, string Body) ComposeTracking(OrderTrackingNotification notification, Uri orderUrl)
    {
        var order = notification.Order;
        var body = new StringBuilder().AppendLine($"Вітаємо, {order.RecipientName}!")
            .AppendLine($"Номер накладної для замовлення № {order.Id}.").AppendLine()
            .AppendLine($"Перевізник: {order.CarrierName}")
            .AppendLine($"Номер накладної: {notification.TrackingNumber}");
        if (!string.IsNullOrWhiteSpace(order.TrackingUrl))
            body.AppendLine($"Відстежити відправлення: {order.TrackingUrl}");
        body.AppendLine().AppendLine("Переглянути замовлення:").AppendLine(orderUrl.AbsoluteUri);
        return ($"Накладна для замовлення № {order.Id}", body.ToString());
    }

    private async Task SendAsync(OrderEmailOptions settings, MailAddress sender, string recipient,
        string subject, string body, CancellationToken cancellationToken)
    {
        if (settings.Mode == "SendPulse")
        {
            using var httpClient = httpClientFactory.CreateClient("SendPulseEmail");
            using var request = new HttpRequestMessage(HttpMethod.Post, "smtp/emails")
            {
                Content = JsonContent.Create(new
                {
                    email = new
                    {
                        text = body,
                        subject,
                        from = new { name = string.IsNullOrWhiteSpace(sender.DisplayName) ? "ShopRag" : sender.DisplayName, email = sender.Address },
                        to = new[] { new { email = recipient } }
                    }
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.SendPulseApiKey);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var result = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            if (!result.RootElement.TryGetProperty("result", out var accepted) || accepted.ValueKind != JsonValueKind.True ||
                !result.RootElement.TryGetProperty("id", out var messageId) || string.IsNullOrWhiteSpace(messageId.GetString()))
                throw new HttpRequestException("SendPulse did not accept the email.");
            return;
        }

        using var message = new MailMessage(sender, new MailAddress(recipient))
        {
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = body,
            BodyEncoding = Encoding.UTF8
        };
        using var client = new SmtpClient();
        if (settings.Mode == "Pickup")
        {
            Directory.CreateDirectory(settings.PickupDirectory!);
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = settings.PickupDirectory!;
        }
        else
        {
            client.Host = settings.Host!;
            client.Port = settings.Port;
            client.EnableSsl = settings.EnableSsl;
            if (!string.IsNullOrWhiteSpace(settings.Username)) client.Credentials = new NetworkCredential(settings.Username, settings.Password);
        }
        await client.SendMailAsync(message, cancellationToken);
    }
}
