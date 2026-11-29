using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;

namespace SimpleAuctions.Tests;

// Tests for listing the user's own auctions, sorting and filtering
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

    [Fact]
    public async Task AuctionListOptionalyFilteredByTextTransmissionAndMaxPrice()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        await CreateAuctionAsync(client, "Mustang GT", "automatic", 449000m);
        await CreateAuctionAsync(client, "Jaguar E-Type", "manual", 100000m);
        await CreateAuctionAsync(client, "Volvo 240", "automatic", 3695000m);

        Assert.Equal(new[] { "Mustang GT" },
            await GetAuctionNamesAsync(client, "/api/auctions?search=mustang"));
        Assert.Equal(new[] { "Jaguar E-Type" },
            await GetAuctionNamesAsync(client, "/api/auctions?transmission=manual"));
        Assert.Equal(new[] { "Mustang GT", "Jaguar E-Type" },
            await GetAuctionNamesAsync(client, "/api/auctions?maxPrice=500000"));
        Assert.Equal(new[] { "Mustang GT" },
            await GetAuctionNamesAsync(client, "/api/auctions?transmission=automatic&maxPrice=500000"));
    }

    [Fact]
    public async Task MaxPriceFilterUsesHighestBidWhenAuctionHasBids()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());
        var auctionId = await CreateAuctionAsync(seller, "Saab 900 Turbo", startingPrice: 1000m);

        using var bid = await buyer.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, bid.StatusCode);

        Assert.Empty(await GetAuctionNamesAsync(buyer, "/api/auctions?maxPrice=2000"));
        Assert.Equal(new[] { "Saab 900 Turbo" },
            await GetAuctionNamesAsync(buyer, "/api/auctions?maxPrice=5000"));
    }
    [Fact]
    public async Task ActiveFilterSeparatesOngoingAndEndedAuctions()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        await CreateAuctionAsync(client, "Ongoing");
        var endedId = await CreateAuctionAsync(client, "Ended");
        await EndAuctionAsync(endedId);

        Assert.Equal(new[] { "Ongoing" }, await GetAuctionNamesAsync(client, "/api/auctions?active=true"));
        Assert.Equal(new[] { "Ended" }, await GetAuctionNamesAsync(client, "/api/auctions?active=false"));
    }
    
    [Fact]
    public async Task AuctionListCanBeSortedByPriceInBothDirections()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        await CreateAuctionAsync(client, "Mid", startingPrice: 500000m);
        await CreateAuctionAsync(client, "Cheap", startingPrice: 100000m);
        await CreateAuctionAsync(client, "Expensive", startingPrice: 3000000m);

        Assert.Equal(new[] { "Cheap", "Mid", "Expensive" },
            await GetAuctionNamesAsync(client, "/api/auctions?sort=price"));
        Assert.Equal(new[] { "Expensive", "Mid", "Cheap" },
            await GetAuctionNamesAsync(client, "/api/auctions?sort=price&order=desc"));
    }

    // Creates an auction through API and returns its id
    private static async Task<int> CreateAuctionAsync(
         HttpClient client, string name, string? transmission = null, decimal startingPrice = 1000m)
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
    // Ends an auction by moving its end time back in the test database
    private async Task EndAuctionAsync(int auctionId)
    {
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP(6) - INTERVAL 1 DAY WHERE id = @id;", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();
    }
}