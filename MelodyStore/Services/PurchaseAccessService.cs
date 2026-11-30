using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using MelodyStore.Models;
using Microsoft.AspNetCore.DataProtection;

namespace MelodyStore.Services;

public sealed class PurchaseAccessService(IDataProtectionProvider protection)
{
    private const string CookieName = "MelodyStore.Purchases";
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);
    private readonly ITimeLimitedDataProtector _protector = protection
        .CreateProtector("MelodyStore.CheckoutPurchases.v1").ToTimeLimitedDataProtector();

    public PurchaseBuyer GetBuyer(HttpContext context) => new(
        context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirstValue(ClaimTypes.Email)?.Trim() ?? string.Empty
            : string.Empty,
        ReadOrderIds(context));

    // Issue purchase proof only when this browser creates an order, never from a public order URL.
    public void RememberOrder(HttpContext context, int orderId)
    {
        var ids = ReadOrderIds(context).Append(orderId).Distinct().TakeLast(50).ToArray();
        context.Response.Cookies.Append(CookieName, _protector.Protect(JsonSerializer.Serialize(ids), Lifetime),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = Lifetime,
                Path = "/"
            });
    }

    private HashSet<int> ReadOrderIds(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(CookieName, out var cookie))
        {
            return [];
        }

        try
        {
            var payload = _protector.Unprotect(cookie, out _);
            return (JsonSerializer.Deserialize<int[]>(payload) ?? []).Where(id => id > 0).TakeLast(50).ToHashSet();
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            return [];
        }
    }
}
