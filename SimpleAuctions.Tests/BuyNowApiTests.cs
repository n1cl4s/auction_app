using System.Net;
using System.Net.Http.Json;
using MySqlConnector;
using System.Text.Json;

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
    [Theory]
    [InlineData(7999, HttpStatusCode.Created)]
    [InlineData(8000, HttpStatusCode.BadRequest)]
    public async Task BuyNowAfterHighBidTest(int amount, HttpStatusCode expected)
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

        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount });
        Assert.Equal(HttpStatusCode.Created, bid.StatusCode);

        using var buy = await buyer.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        Assert.Equal(expected, buy.StatusCode);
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
        await TestData.RegisterAndLoginAsync(buyer1, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer2, TestData.UniqueEmail());

        using var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice = 8000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        // Lock the auction, so both purchases have to wait right before they are saved
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var lockAuction = new MySqlCommand(
            "SELECT id FROM auctions WHERE id = @id FOR UPDATE;", connection, transaction);
        lockAuction.Parameters.AddWithValue("@id", auctionId);
        Assert.Equal(auctionId, Convert.ToInt32(await lockAuction.ExecuteScalarAsync()));

        // Both buyers buy the car through the API
        var purchase1 = buyer1.PostAsync($"/api/auctions/{auctionId}/buy-now", null);
        var purchase2 = buyer2.PostAsync($"/api/auctions/{auctionId}/buy-now", null);

        // Wait until both purchases are stopped by the lock
        await using var waiting = new MySqlCommand(
            "SELECT COUNT(*) FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT';",
            connection, transaction);
        var waitingCount = 0;
        for (var i = 0; i < 100 && waitingCount < 2; i++)
        {
            await Task.Delay(100);
            waitingCount = Convert.ToInt32(await waiting.ExecuteScalarAsync());
        }
        Assert.Equal(2, waitingCount);

        // Release the lock, only one of them gets the car
        await transaction.CommitAsync();
        using var response1 = await purchase1;
        using var response2 = await purchase2;
        var codes = new[] { response1.StatusCode, response2.StatusCode }.Order().ToArray();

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

    // Buy now on an auction that has not started is rejected
    [Fact]
    public async Task BuyNowBeforeStartTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        // Two auctions with buy now: one starts tomorrow, one has already started
        var auctionIds = new List<int>();
        foreach (var startTime in new DateTimeOffset?[] { DateTimeOffset.UtcNow.AddDays(1), null })
        {
            using var create = await seller.PostAsJsonAsync("/api/auctions", new
            {
                name = "Volvo V70",
                startTime,
                endTime = DateTimeOffset.UtcNow.AddDays(2),
                startingPrice = 5000m,
                buyNowPrice = 8000m
            });
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            auctionIds.Add(int.Parse(create.Headers.Location!.ToString().Split('/').Last()));
        }

        // Buy now before start is rejected
        using var early = await buyer.PostAsync($"/api/auctions/{auctionIds[0]}/buy-now", null);
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("not started", await early.Content.ReadAsStringAsync());

        // Buy now on the started auction works
        using var ok = await buyer.PostAsync($"/api/auctions/{auctionIds[1]}/buy-now", null);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);

        // The auction that has not started can still be bought later: a second try is also 400, not 409 "already sold"
        using var again = await buyer.PostAsync($"/api/auctions/{auctionIds[0]}/buy-now", null);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }
}
