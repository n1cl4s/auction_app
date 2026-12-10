using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class BidApiTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task BuyerPlacesBidThatIsPersistedAndVisibleInAuctionHistory()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        Assert.Equal(HttpStatusCode.Created, auctionResponse.StatusCode);
        var auctionUrl = auctionResponse.Headers.Location!.ToString();
        var auctionId = int.Parse(auctionUrl.Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var bid = await buyer.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 1000m });
        Assert.Equal(HttpStatusCode.Created, bid.StatusCode);

        using var bidHistory = await buyer.GetAsync($"/api/auctions/{auctionId}/bids");
        Assert.Equal(HttpStatusCode.OK, bidHistory.StatusCode);
        using var historyJson = JsonDocument.Parse(await bidHistory.Content.ReadAsStringAsync());
        var savedBid = Assert.Single(historyJson.RootElement.EnumerateArray());
        Assert.Equal(1000m, savedBid.GetProperty("amount").GetDecimal());

        using var auction = await buyer.GetAsync(auctionUrl);
        using var auctionJson = JsonDocument.Parse(await auction.Content.ReadAsStringAsync());
        Assert.Equal(1000m, auctionJson.RootElement.GetProperty("currentPrice").GetDecimal());
    }

    [Fact]
    public async Task BidRequiresLoginAndWholeKronor()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        using var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        using var anonymousBid = await buyer.PostAsJsonAsync(
            $"/api/auctions/{auctionId}/bids", new { amount = 1000.5m });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousBid.StatusCode);

        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());
        using var invalidBid = await buyer.PostAsJsonAsync(
            $"/api/auctions/{auctionId}/bids", new { amount = 1000.5m });
        Assert.Equal(HttpStatusCode.BadRequest, invalidBid.StatusCode);
    }

    [Theory]
    [InlineData("{\"amount\":\"abc\"}")]
    [InlineData("{\"amount\":99999999999999999999999999999999}")]
    public async Task MalformedBidAmountReturnsBadRequest(string json)
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        using var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await buyer.PostAsync($"/api/auctions/{auctionId}/bids", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BidAmountsMustFitDatabaseRange()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        using var create = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        foreach (var amount in new[] { 10_000_000_000m, 99_999_999_999m })
        {
            using var invalid = await buyer.PostAsJsonAsync(
                $"/api/auctions/{auctionId}/bids", new { amount });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Contains("9999999999", await invalid.Content.ReadAsStringAsync());
        }

        using var emptyHistory = await buyer.GetAsync($"/api/auctions/{auctionId}/bids");
        Assert.Equal(HttpStatusCode.OK, emptyHistory.StatusCode);
        using var emptyJson = JsonDocument.Parse(await emptyHistory.Content.ReadAsStringAsync());
        Assert.Empty(emptyJson.RootElement.EnumerateArray());

        foreach (var amount in new[] { 9_999_999m, 9_999_999_999m })
        {
            using var valid = await buyer.PostAsJsonAsync(
                $"/api/auctions/{auctionId}/bids", new { amount });
            Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
        }

        using var history = await buyer.GetAsync($"/api/auctions/{auctionId}/bids");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        using var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        var amounts = historyJson.RootElement.EnumerateArray()
            .Select(bid => bid.GetProperty("amount").GetDecimal());
        Assert.Equal(new[] { 9_999_999_999m, 9_999_999m }, amounts);
    }

    [Fact]
    public async Task OwnBidForbiddenTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());

        using var bid = await seller.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 100m });

        Assert.Equal(HttpStatusCode.Forbidden, bid.StatusCode);
    }

    [Fact]
    public async Task LowRaiseApiTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var first = await buyer.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 1000m });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var second = await buyer.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 1999m });
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
    }

    [Fact]
    public async Task MissingAuctionBidTest()
    {
        await fixture.ResetDatabaseAsync();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var bid = await buyer.PostAsJsonAsync("/api/auctions/999999/bids", new { amount = 1000m });

        Assert.Equal(HttpStatusCode.NotFound, bid.StatusCode);
    }

    [Fact]
    public async Task StartPriceApiTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = $"Auction-{Guid.NewGuid():N}",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        using var bid = await buyer.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 4999m });

        Assert.Equal(HttpStatusCode.BadRequest, bid.StatusCode);
    }


    // A user can see the auctions they have bid on
    [Fact]
    public async Task MyBidsTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });

        using var response = await bidder.GetAsync("/api/auctions/bidded");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var auction = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(auctionId, auction.GetProperty("id").GetInt32());
    }

    // Ended auctions still show up in my bids
    [Fact]
    public async Task MyBidsEndedTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });

        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET end_time = UTC_TIMESTAMP() - INTERVAL 1 HOUR WHERE id = @id", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        await command.ExecuteNonQueryAsync();

        using var response = await bidder.GetAsync("/api/auctions/bidded");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var auction = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(auctionId, auction.GetProperty("id").GetInt32());
    }

    // Several bids on the same auction show it only once
    [Fact]
    public async Task MyBidsOnlyOnceTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var bidder = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var auctionResponse = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var auctionId = int.Parse(auctionResponse.Headers.Location!.ToString().Split('/').Last());
        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        using var first = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        using var second = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 6000m });
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);

        using var response = await bidder.GetAsync("/api/auctions/bidded");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Single(json.RootElement.EnumerateArray());
    }


    // My bids requires login
    [Fact]
    public async Task MyBidsLoginTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/api/auctions/bidded");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }


    // Auctions where only someone else has bid are not in my list
    [Fact]
    public async Task MyBidsOnlyMineTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var me = fixture.CreateClient();
        using var other = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());

        var mine = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var mineId = int.Parse(mine.Headers.Location!.ToString().Split('/').Last());
        var others = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Saab 900",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m
        });
        var othersId = int.Parse(others.Headers.Location!.ToString().Split('/').Last());

        await TestData.RegisterAndLoginAsync(me, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(other, TestData.UniqueEmail());
        using var myBid = await me.PostAsJsonAsync($"/api/auctions/{mineId}/bids", new { amount = 5000m });
        using var otherBid = await other.PostAsJsonAsync($"/api/auctions/{othersId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.Created, otherBid.StatusCode);

        using var response = await me.GetAsync("/api/auctions/bidded");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var auction = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(mineId, auction.GetProperty("id").GetInt32());
    }


    // Four bids of the same amount at the same time: only one is accepted
    [Fact]
    public async Task ConcurrentBidsTest()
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
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auctionId = int.Parse(create.Headers.Location!.ToString().Split('/').Last());

        var bidders = new List<HttpClient>();
        for (int i = 0; i < 4; i++)
        {
            var bidder = fixture.CreateClient();
            await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
            bidders.Add(bidder);
        }

        var results = await Task.WhenAll(bidders.Select(b =>
            b.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m })));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.BadRequest));

        using var history = await seller.GetAsync($"/api/auctions/{auctionId}/bids");
        using var json = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        Assert.Single(json.RootElement.EnumerateArray());

        foreach (var b in bidders) b.Dispose();
    }


    // A bid on an auction without starting price in the database is rejected
    [Fact]
    public async Task BidWithoutStartPriceTest()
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

        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            "UPDATE auctions SET starting_price = NULL WHERE id = @id", connection);
        command.Parameters.AddWithValue("@id", auctionId);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());

        await TestData.RegisterAndLoginAsync(bidder, TestData.UniqueEmail());
        using var bid = await bidder.PostAsJsonAsync($"/api/auctions/{auctionId}/bids", new { amount = 5000m });
        Assert.Equal(HttpStatusCode.BadRequest, bid.StatusCode);
        Assert.Contains("starting price", await bid.Content.ReadAsStringAsync());

        using var history = await seller.GetAsync($"/api/auctions/{auctionId}/bids");
        using var json = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.EnumerateArray());
    }


    // A bid on an auction that has not started is rejected
    [Fact]
    public async Task BidBeforeStartTest()
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        // Two auctions: one starts tomorrow, one has already started
        var auctionIds = new List<int>();
        foreach (var startTime in new DateTimeOffset?[] { DateTimeOffset.UtcNow.AddDays(1), null })
        {
            using var create = await seller.PostAsJsonAsync("/api/auctions", new
            {
                name = $"Auction-{Guid.NewGuid():N}",
                startTime,
                endTime = DateTimeOffset.UtcNow.AddDays(2),
                startingPrice = 1000m
            });
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            auctionIds.Add(int.Parse(create.Headers.Location!.ToString().Split('/').Last()));
        }

        // Bid on the auction that has not started is rejected
        using var early = await buyer.PostAsJsonAsync($"/api/auctions/{auctionIds[0]}/bids", new { amount = 1000m });
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
        Assert.Contains("not started", await early.Content.ReadAsStringAsync());

        // Same bid on the started auction is accepted
        using var ok = await buyer.PostAsJsonAsync($"/api/auctions/{auctionIds[1]}/bids", new { amount = 1000m });
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);

        // No bid was saved on the auction that has not started
        using var history = await buyer.GetAsync($"/api/auctions/{auctionIds[0]}/bids");
        using var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync());
        Assert.Empty(historyJson.RootElement.EnumerateArray());
    }
}
