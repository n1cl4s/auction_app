using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimpleAuctions.Tests;

// Tests for listing the user's own auctions
[Collection(AuctionApiCollection.Name)]
public sealed class AuctionListingTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task MyAuctionsRequiresLoginAndReturnsOnlyOwnAuctions()
    {
        await fixture.ResetDatabaseAsync();
        using var anonymous = fixture.CreateClient();
        using var seller = fixture.CreateClient();
        using var otherSeller = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(otherSeller, TestData.UniqueEmail());
        await CreateAuctionAsync(seller, "Mine 1");
        await CreateAuctionAsync(seller, "Mine 2");
        await CreateAuctionAsync(otherSeller, "Not mine");

        using var anonymousResponse = await anonymous.GetAsync("/api/auctions/mine");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);

        var names = await GetAuctionNamesAsync(seller, "/api/auctions/mine");
        Assert.Equal(2, names.Count);
        Assert.Contains("Mine 1", names);
        Assert.Contains("Mine 2", names);
        Assert.DoesNotContain("Not mine", names);
    }

    // Creates an auction API and returns its id
    private static async Task<int> CreateAuctionAsync(
        HttpClient client, string name, string? transmission = null, decimal? startingPrice = null)
    {
        using var response = await client.PostAsJsonAsync("/api/auctions", new
        {
            name,
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            transmission,
            startingPrice
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return int.Parse(response.Headers.Location!.ToString().Split('/').Last());
    }

    // Calls a list endpoint and returns only the auction names
    private static async Task<List<string>> GetAuctionNamesAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.EnumerateArray()
            .Select(auction => auction.GetProperty("name").GetString()!)
            .ToList();
    }
}