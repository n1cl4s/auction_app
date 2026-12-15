using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class MissingDataTests(AuctionApiFixture fixture)
{
    // An auction that does not exist gives 404
    [Fact]
    public async Task MissingAuctionTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/api/auctions/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // You cannot register without an email
    [Fact]
    public async Task RegisterWithoutEmailTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/users", new { password = TestData.Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // An image must say what type it is
    [Fact]
    public async Task ImageWithoutTypeTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        using var create = await client.PostAsJsonAsync("/api/auctions", new
        {
            name = "Image test car",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auction = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = auction.GetProperty("id").GetInt32();

        using var content = new ByteArrayContent([1, 2, 3]);
        using var response = await client.PostAsync($"/api/auctions/{id}/images", content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    // A user who is deleted in the middle of a request gives 404
    [Fact]
    public async Task MissingUserTest()
    {
        await fixture.ResetDatabaseAsync();
        var users = new Mock<IUserRepository>();
        using var client = fixture.CreateClientWithServices(services => services.AddScoped(_ => users.Object));
        string email = TestData.UniqueEmail();
        await TestData.RegisterAndLoginAsync(client, email);

        using var scope = fixture.Services.CreateScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserRepository>().GetByEmail(email);
        Assert.NotNull(user);

        // The mock finds the user: 200
        users.Setup(r => r.GetById(user.Id)).ReturnsAsync(user);
        using var found = await client.GetAsync($"/api/users/{user.Id}");
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);

        // The mock does not find the user: 404
        users.Setup(r => r.GetById(user.Id)).ReturnsAsync((User?)null);
        using var missing = await client.GetAsync($"/api/users/{user.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
