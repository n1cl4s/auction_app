using System.Net;
using System.Net.Http.Json;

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
    
}