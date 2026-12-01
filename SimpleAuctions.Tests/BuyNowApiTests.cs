using System.Net;
using System.Net.Http.Json;
using MySqlConnector;
using System. Text.Json;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class BuyNowApiTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task BuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
    }
        [Fact]
    public async Task OwnBuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());

        using var buy = await seller.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.Forbidden, buy.StatusCode);
    }

    
    [Fact]
    public async Task AlreadyBoughtTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var first = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);
        using var second = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    
    [Fact]
    public async Task BuyNowLoginTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var anonymous = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());

        using var buy = await anonymous.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.Unauthorized, buy.StatusCode);
    }

    
    [Fact]
    public async Task MissingAuctionBuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var buy = await buyer.PostAsync("/api/auctions/999999/buy-now", null);

        Assert.Equal(HttpStatusCode.NotFound, buy.StatusCode);
    }

        [Fact]
    public async Task NoBuyNowPriceTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.BadRequest, buy.StatusCode);
    }


    
    [Fact]
    public async Task EndedAuctionBuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());

        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP() - INTERVAL 1 HOUR WHERE id = @id;", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();

        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());
        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.BadRequest, buy.StatusCode);
    }

    
    // After buy now the auction is sold, so new bids should be rejected
    [Fact]
    public async Task BidAfterBuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());

        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);
        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 6000m });

        Assert.Equal(HttpStatusCode.BadRequest, bid.StatusCode);
    }

    
    // Buy now is only allowed while the highest bid is lower than the buy now price
    [Fact]
    public async Task BuyNowAfterHighBidTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 9000m });
        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(HttpStatusCode.BadRequest, buy.StatusCode);
    }

    
    // Two buyers at the same time: one gets 201, the other 409, never 500
    [Fact]
    public async Task ConcurrentBuyNowTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer1 = fixture.CreateClient();
        using var buyer2 = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer1, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer2, TestData.UniqueEmail());

        var results = await Task.WhenAll(
            buyer1.PostAsync($"/api/auctions/{auctionId}/buy-now", null),
            buyer2.PostAsync($"/api/auctions/{auctionId}/buy-now", null));
        var codes = results.Select(r => r.StatusCode).OrderBy(c => c).ToList();

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], codes);
    }

    
    // After buy now the auction should show as ended with the buyer as winner
    [Fact]
    public async Task BuyNowWinnerTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);
        using var buyJson = JsonDocument.Parse(await buy.Content.ReadAsStringAsync());
        var buyerId = buyJson.RootElement.GetProperty("buyerId").GetInt32();

        using var detail = await buyer.GetAsync($"/api/auctions/{auctionId}");
        using var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());

        Assert.True(detailJson.RootElement.GetProperty("ended").GetBoolean());
        Assert.Equal(buyerId, detailJson.RootElement.GetProperty("winnerId").GetInt32());
    }
    
}