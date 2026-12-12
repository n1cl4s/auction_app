using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class BlockedAdminTests(AuctionApiFixture fixture)
{
    // An admin who gets blocked is stopped everywhere
    [Theory]
    [InlineData("GET", "/api/admin/users")]
    [InlineData("PATCH", "/api/admin/users/99/block")]
    [InlineData("PATCH", "/api/admin/users/99/unblock")]
    [InlineData("GET", "/api/auth/login")]
    [InlineData("GET", "/api/auth/admin")]
    public async Task BlockedAdminIsStoppedTest(string method, string path)
    {
        await fixture.ResetDatabaseAsync();
        var users = new Mock<IUserRepository>();
        using var client = fixture.CreateClientWithServices(services => services.AddScoped(_ => users.Object));
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // The mock says the user is an admin, so the user is let in
        var admin = new User(1, "admin@example.test", "hash", IsAdmin: true);
        users.Setup(r => r.GetById(It.IsAny<int>())).ReturnsAsync(admin);
        Assert.NotEqual(HttpStatusCode.Unauthorized, await SendAsync());

        // Now the mock says the admin is blocked, so the same request is stopped
        users.Setup(r => r.GetById(It.IsAny<int>())).ReturnsAsync(admin with { IsBlocked = true });
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync());

        // Log in again, now the mock says the user does not exist
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        users.Setup(r => r.GetById(It.IsAny<int>())).ReturnsAsync((User?)null);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync());

        async Task<HttpStatusCode> SendAsync()
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method == "PATCH")
                request.Content = JsonContent.Create(new { reason = "Spam" });
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
    }
}
