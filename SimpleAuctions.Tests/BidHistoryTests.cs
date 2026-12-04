using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class BidHistoryTests(AuctionApiFixture fixture)
{
    // A visitor sees the bids with the highest first
    [Fact]
    public async Task BidHistoryOrderTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidderA = fixture.CreateClient();
        using var bidderB = fixture.CreateClient();
        using var visitor = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        await TestData.RegisterAndLoginAsync(bidderA, TestData.UniqueEmail());
        using var bidA = await bidderA.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, bidA.StatusCode);
        await TestData.RegisterAndLoginAsync(bidderB, TestData.UniqueEmail());
        using var bidB = await bidderB.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 6000m });
        Assert.Equal(HttpStatusCode.Created, bidB.StatusCode);

        using var response = await visitor.GetAsync($"/api/auctions/{auctionId}/bids");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var amounts = json.RootElement.EnumerateArray().Select(b => b.GetProperty("amount").GetDecimal()).ToList();
        Assert.Equal([6000m, 5000m], amounts);
    }

    // An auction without bids has an empty history
    [Fact]
    public async Task EmptyBidHistoryTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var visitor = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        using var response = await visitor.GetAsync($"/api/auctions/{auctionId}/bids");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.EnumerateArray());
    }

    
    // Bid history for an auction that does not exist gives 404
    [Fact]
    public async Task BidHistoryMissingAuctionTest()
    {
        await fixture.ResetDatabaseAsync();
        using var visitor = fixture.CreateClient();

        using var list = await visitor.GetAsync("/api/auctions");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Equal(0, listJson.RootElement.GetArrayLength());

        using var response = await visitor.GetAsync("/api/auctions/999/bids");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}