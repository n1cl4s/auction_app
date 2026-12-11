using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class LoginLimitTests(AuctionApiFixture fixture)
{
    // Too many login attempts from one address does not stop another address
    [Fact]
    public async Task LoginLimitIsPerAddressTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClientWithServices(services =>
            services.AddSingleton<IStartupFilter, AddressFromHeader>());

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, await LoginFrom(client, "10.0.0.1"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginFrom(client, "10.0.0.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginFrom(client, "10.0.0.2"));
    }

    private static async Task<HttpStatusCode> LoginFrom(HttpClient client, string address)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login");
        request.Headers.Add("Test-Address", address);
        request.Content = JsonContent.Create(new { email = "nobody@example.test", password = TestData.Password });
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    // Lets the test choose which address the request comes from
    private sealed class AddressFromHeader : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextStep) =>
            {
                if (context.Request.Headers.TryGetValue("Test-Address", out var address))
                    context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
                return nextStep(context);
            });
            next(app);
        };
    }
}
