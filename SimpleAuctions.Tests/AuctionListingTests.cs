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


    // Auctions can be sorted by end time, soonest first or last first
    [Fact]
    public async Task AuctionListCanBeSortedByEndTime()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // Created in a different order than the end times, so id order is not the same as end time order
        foreach (var (name, days) in new[] { ("Late", 3), ("Soon", 1), ("Middle", 2) })
        {
            using var response = await client.PostAsJsonAsync("/api/auctions", new
            {
                name,
                endTime = DateTimeOffset.UtcNow.AddDays(days),
                startingPrice = 1000m
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // Soonest end time first
        Assert.Equal(new[] { "Soon", "Middle", "Late" },
            await GetAuctionNamesAsync(client, "/api/auctions?sort=endtime"));
        // Latest end time first
        Assert.Equal(new[] { "Late", "Middle", "Soon" },
            await GetAuctionNamesAsync(client, "/api/auctions?sort=endtime&order=desc"));
    }


    // Auctions can be filtered by fuel type
    [Fact]
    public async Task AuctionListCanBeFilteredByFuelType()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // Two diesel cars and one petrol car
        foreach (var (name, fuelType) in new[] { ("Volvo", "Diesel"), ("Saab", "Petrol"), ("Audi", "Diesel") })
        {
            using var response = await client.PostAsJsonAsync("/api/auctions", new
            {
                name,
                endTime = DateTimeOffset.UtcNow.AddDays(1),
                startingPrice = 1000m,
                fuelType
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // Only the diesel cars are listed
        Assert.Equal(new[] { "Volvo", "Audi" },
            await GetAuctionNamesAsync(client, "/api/auctions?fuelType=Diesel"));
        // A fuel type no car has gives an empty list
        Assert.Empty(await GetAuctionNamesAsync(client, "/api/auctions?fuelType=Electric"));
    }

    // Auctions can be sorted by name, model year and mileage
    [Theory]
    [InlineData("name", "Audi,Saab,Volvo")]
    [InlineData("year", "Volvo,Saab,Audi")]
    [InlineData("mileage", "Saab,Volvo,Audi")]
    public async Task AuctionListCanBeSortedByCarDetails(string sort, string expected)
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // Every sort gives a different order, and none is the same as the id order (Volvo, Audi, Saab)
        foreach (var (name, modelYear, mileageKm) in new[] { ("Volvo", 2010, 200000u), ("Audi", 2020, 300000u), ("Saab", 2015, 100000u) })
        {
            using var response = await client.PostAsJsonAsync("/api/auctions", new
            {
                name,
                endTime = DateTimeOffset.UtcNow.AddDays(1),
                startingPrice = 1000m,
                modelYear,
                mileageKm
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        Assert.Equal(expected.Split(','),
            await GetAuctionNamesAsync(client, $"/api/auctions?sort={sort}"));
    }


    // An auction with a start time in the future has not started and is not active
    [Fact]
    public async Task AuctionNotStartedIsNotActive()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // One auction starts tomorrow, one has no start time (starts now)
        foreach (var (name, startTime) in new (string, DateTimeOffset?)[] { ("Later", DateTimeOffset.UtcNow.AddDays(1)), ("Now", null) })
        {
            using var response = await client.PostAsJsonAsync("/api/auctions", new
            {
                name,
                startTime,
                endTime = DateTimeOffset.UtcNow.AddDays(2),
                startingPrice = 1000m
            });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // Both auctions exist
        Assert.Equal(new[] { "Later", "Now" },
            await GetAuctionNamesAsync(client, "/api/auctions"));
        // Only the started one is active
        Assert.Equal(new[] { "Now" },
            await GetAuctionNamesAsync(client, "/api/auctions?active=true"));
    }

    // Auctions can be filtered by status: not started, ongoing or ended
    [Theory]
    [InlineData("upcoming", "Upcoming")]
    [InlineData("active", "Ongoing")]
    [InlineData("closed", "Ended")]
    public async Task AuctionListCanBeFilteredByStatus(string status, string expected)
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());

        // One auction in each status
        using var upcoming = await client.PostAsJsonAsync("/api/auctions", new
        {
            name = "Upcoming",
            startTime = DateTimeOffset.UtcNow.AddDays(1),
            endTime = DateTimeOffset.UtcNow.AddDays(2),
            startingPrice = 1000m
        });
        Assert.Equal(HttpStatusCode.Created, upcoming.StatusCode);
        await CreateAuctionAsync(client, "Ongoing");
        await EndAuctionAsync(await CreateAuctionAsync(client, "Ended"));

        // Without a filter all three are listed
        Assert.Equal(3, (await GetAuctionNamesAsync(client, "/api/auctions")).Count);
        // The filter gives only the auction with that status
        Assert.Equal(new[] { expected },
            await GetAuctionNamesAsync(client, $"/api/auctions?status={status}"));
    }


    // A status that does not exist is rejected instead of ignored
    [Theory]
    [InlineData("xyz", 400)]      // does not exist
    [InlineData("closd", 400)]    // misspelled
    [InlineData("closed", 200)]   // correct
    [InlineData("CLOSED", 200)]   // capital letters are allowed
    [InlineData("", 200)]         // empty means no filter
    public async Task InvalidStatusFilterTest(string status, int expectedStatus)
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync($"/api/auctions?status={status}");

        Assert.Equal(expectedStatus, (int)response.StatusCode);
        if (expectedStatus == 400)
            Assert.Contains("upcoming, active or closed", await response.Content.ReadAsStringAsync());
    }


    // A car that is bought with buy now is ended, even if the end time has not passed
    [Theory]
    [InlineData("status=active", "Free")]
    [InlineData("active=true", "Free")]
    [InlineData("status=closed", "Sold")]
    [InlineData("active=false", "Sold")]
    public async Task BoughtAuctionIsClosedTest(string filter, string expected)
    {
        await fixture.ResetDatabaseAsync();
        using var seller = fixture.CreateClient();
        using var buyer = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(seller, TestData.UniqueEmail());
        await TestData.RegisterAndLoginAsync(buyer, TestData.UniqueEmail());

        // Two auctions with buy now, only the first one is bought
        var auctionIds = new List<string>();
        foreach (var name in new[] { "Sold", "Free" })
        {
            using var create = await seller.PostAsJsonAsync("/api/auctions", new
            {
                name,
                endTime = DateTimeOffset.UtcNow.AddDays(1),
                startingPrice = 5000m,
                buyNowPrice = 8000m
            });
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            auctionIds.Add(create.Headers.Location!.ToString().Split('/').Last());
        }
        using var buy = await buyer.PostAsync($"/api/auctions/{auctionIds[0]}/buy-now", null);
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);

        Assert.Equal(new[] { expected },
            await GetAuctionNamesAsync(buyer, $"/api/auctions?{filter}"));
    }
}
