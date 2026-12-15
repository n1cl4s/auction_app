using System.Net.Http.Json;

namespace SimpleAuctions.Tests;

internal static class TestData
{
    public const string Password = "TestPassword123!";

    public static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.test";

    public static async Task RegisterAndLoginAsync(HttpClient client, string email)
    {
        using var registration = await client.PostAsJsonAsync("/api/users", new { email, password = Password });
        registration.EnsureSuccessStatusCode();

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        login.EnsureSuccessStatusCode();
    }

    public static async Task<int> CreateAuctionAsync(
        HttpClient seller,
        decimal? buyNowPrice = 8000m,
        DateTimeOffset? startTime = null,
        DateTimeOffset? endTime = null)
    {
        using var response = await seller.PostAsJsonAsync("/api/auctions", new
        {
            name = "Volvo V70",
            startTime,
            endTime = endTime ?? DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 5000m,
            buyNowPrice
        });
        response.EnsureSuccessStatusCode();
        return int.Parse(response.Headers.Location!.ToString().Split('/').Last());
    }
}
