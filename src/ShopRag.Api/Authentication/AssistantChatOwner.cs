using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace ShopRag.Api.Authentication;

public sealed class AssistantChatOwner(IDataProtectionProvider dataProtection)
{
    private const string Cookie = "ShopRag.AssistantGuest";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private readonly ITimeLimitedDataProtector protector = dataProtection.CreateProtector("ShopRag.AssistantGuest.v1")
        .ToTimeLimitedDataProtector();

    public string? Resolve(HttpContext context, bool issueGuestCookie = false)
    {
        if (context.User.Identity?.IsAuthenticated == true)
            return Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
                ? $"account:{customerId:N}" : null;

        if (context.Request.Cookies.TryGetValue(Cookie, out var value))
        {
            try
            {
                if (Guid.TryParseExact(protector.Unprotect(value), "N", out var guestId)) return $"guest:{guestId:N}";
            }
            catch (CryptographicException)
            {
                // Expired and invalid cookies are treated as absent.
            }
        }

        if (!issueGuestCookie) return null;
        var id = Guid.NewGuid();
        context.Response.Cookies.Append(Cookie, protector.Protect(id.ToString("N"), Lifetime), new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/assistant",
            MaxAge = Lifetime
        });
        return $"guest:{id:N}";
    }
}
