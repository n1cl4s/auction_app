using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class AuctionResultTests(AuctionApiFixture fixture)
{
    // When time is up, the highest bidder wins
    [Fact]
    public async Task HighestBidderWinsTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidderA = fixture.CreateClient();
        using var bidderB = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        await TestData.RegisterAndLoginAsync(bidderA, TestData.UniqueEmail());
        using var bidA = await bidderA.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, bidA.StatusCode);
        await TestData.RegisterAndLoginAsync(bidderB, TestData.UniqueEmail());
        using var bidB = await bidderB.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 6000m });
        Assert.Equal(HttpStatusCode.Created, bidB.StatusCode);
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP() - INTERVAL 1 HOUR WHERE id = @id", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();

        using var bidsResponse = await seller.GetAsync($"/api/auctions/{auctionId}/bids");
        using var bids = JsonDocument.Parse(await bidsResponse.Content.ReadAsStringAsync());
        int bidderBId = bids.RootElement[0].GetProperty("buyerId").GetInt32();

        using var response = await seller.GetAsync($"/api/auctions/{auctionId}");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("ended").GetBoolean());
        Assert.Equal(bidderBId, json.RootElement.GetProperty("winnerId").GetInt32());
    }

    
    // An ended auction without bids has no winner
    [Fact]
    public async Task NoBidsNoWinnerTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP() - INTERVAL 1 HOUR WHERE id = @id", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();

        using var response = await seller.GetAsync($"/api/auctions/{auctionId}");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("ended").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("winnerId").ValueKind);
    }

     // An ended auction with only one bid is won by that bidder
    [Fact]
    public async Task OneBidWinsTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, bid.StatusCode);
        using var bidJson = JsonDocument.Parse(await bid.Content.ReadAsStringAsync());
        int bidderId = bidJson.RootElement.GetProperty("buyerId").GetInt32();

        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP() - INTERVAL 1 HOUR WHERE id = @id", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();

        using var response = await seller.GetAsync($"/api/auctions/{auctionId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("ended").GetBoolean());
        Assert.Equal(bidderId, json.RootElement.GetProperty("winnerId").GetInt32());
    }
}