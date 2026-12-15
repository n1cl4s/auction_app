using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Caching.Memory;
using SimpleAuctions.Models;

namespace SimpleAuctions.Security;

public static class AuthenticationSession
{
    private const string SessionIdClaim = "SessionId";
    private const string SessionVersionClaim = "SessionVersion";

    public const string CookieName = "SimpleAuctions.Session";

    private static readonly TimeSpan SessionTimeout =
        TimeSpan.FromMinutes(30);

    // Creates a new authentication session after successful login.
    public static async Task SignInAsync(
        HttpContext context, User user)
    {
        var cache = context.RequestServices
            .GetRequiredService<IMemoryCache>();

        // Revoke the previous authentication session.
        RevokePreviousSession(context, cache);

        var sessionId = Guid.NewGuid().ToString("N");

        cache.Set(
            GetCacheKey(sessionId),
            user.Id,
            new MemoryCacheEntryOptions
            {
                SlidingExpiration = SessionTimeout
            });

        var claims = new[]
        {
            new Claim(
                ClaimTypes.NameIdentifier,
                user.Id.ToString()),

            new Claim(
                SessionIdClaim,
                sessionId),

            new Claim(
                SessionVersionClaim,
                user.SessionVersion.ToString())
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        try
        {
            await context.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties
                {
                    IsPersistent = false,
                    AllowRefresh = true
                });
        }
        catch
        {
            cache.Remove(GetCacheKey(sessionId));
            throw;
        }
    }

    // Revokes the current session and removes the cookie.
    public static async Task SignOutAsync(HttpContext context)
    {
        var cache = context.RequestServices
            .GetRequiredService<IMemoryCache>();

        RevokePreviousSession(context, cache);

        await context.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        context.User = new ClaimsPrincipal(
            new ClaimsIdentity());
    }

    // Returns the authenticated user's ID.
    public static int? GetUserId(HttpContext context)
    {
        return ReadIntClaim(
            context, ClaimTypes.NameIdentifier);
    }

    // Returns the session version stored during login.
    public static int? GetSessionVersion(HttpContext context)
    {
        return ReadIntClaim(
            context, SessionVersionClaim);
    }

    // Verifies that the authentication session is still active.
    public static bool IsActive(HttpContext context)
    {
        var sessionId = context.User
            .FindFirst(SessionIdClaim)?.Value;

        var userId = GetUserId(context);

        if (sessionId is null || userId is null)
            return false;

        var cache = context.RequestServices
            .GetRequiredService<IMemoryCache>();

        return cache.TryGetValue<int>(
            GetCacheKey(sessionId), out var storedUserId)
            && storedUserId == userId.Value;
    }

    // Removes the previous session from the server-side cache.
    private static void RevokePreviousSession(
        HttpContext context, IMemoryCache cache)
    {
        var sessionId = context.User
            .FindFirst(SessionIdClaim)?.Value;

        if (sessionId is not null)
        {
            cache.Remove(GetCacheKey(sessionId));
        }
    }

    private static int? ReadIntClaim(
        HttpContext context, string claimType)
    {
        if (context.User.Identity?.IsAuthenticated != true)
            return null;

        var value = context.User.FindFirst(claimType)?.Value;

        return int.TryParse(value, out var result)
            ? result
            : null;
    }

    private static string GetCacheKey(string sessionId)
    {
        return $"AuthSession:{sessionId}";
    }
}
