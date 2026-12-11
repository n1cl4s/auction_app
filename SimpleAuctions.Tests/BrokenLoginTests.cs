using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SimpleAuctions.Middleware;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class BrokenLoginTests(AuctionApiFixture fixture)
{
    // A login where an id is missing or wrong is not active
    [Theory]
    [InlineData(null, "abc")]      // no user id
    [InlineData("hello", "abc")]   // the user id is not a number
    [InlineData("1", null)]        // no session id
    public void LoginWithoutIdIsNotActiveTest(string? userId, string? sessionId)
    {
        // Claims are what the login cookie says about the user
        var claims = new List<Claim>();
        if (userId is not null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        if (sessionId is not null)
            claims.Add(new Claim("SessionId", sessionId));
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
        };

        Assert.False(AuthenticationSession.IsActive(context));
    }

    // Logged in without a user id: stopped with 401. Not logged in: let through
    [Theory]
    [InlineData(true, 401)]
    [InlineData(false, 200)]
    public async Task LoginWithoutUserIdIsStoppedTest(bool loggedIn, int expectedStatus)
    {
        await fixture.ResetDatabaseAsync();
        using var scope = fixture.Services.CreateScope();
        var services = scope.ServiceProvider;
        var context = new DefaultHttpContext
        {
            RequestServices = services,
            User = loggedIn ? new ClaimsPrincipal(new ClaimsIdentity("test")) : new ClaimsPrincipal()
        };

        // Remember if the request is let through to the rest of the app
        var letThrough = false;
        var middleware = new SessionSecurityMiddleware(_ =>
        {
            letThrough = true;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(context,
            services.GetRequiredService<UserRepository>(), services.GetRequiredService<AuditLogRepository>());

        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.Equal(!loggedIn, letThrough);
    }

    // If the login breaks at the end, no session is left behind
    [Fact]
    public async Task BrokenLoginLeavesNoSessionTest()
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var services = new ServiceCollection()
            .AddSingleton<IMemoryCache>(cache)
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };

        // The service that creates the cookie is missing, so the login breaks
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => AuthenticationSession.SignInAsync(context, new User(1, "user@example.test", "hash")));

        Assert.Equal(0, cache.Count);
    }
}
