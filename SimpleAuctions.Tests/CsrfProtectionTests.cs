using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class CsrfProtectionTests(AuctionApiFixture fixture)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CsrfCookie_IsOnlySecureInProduction(bool production)
    {
        await fixture.ResetDatabaseAsync();
        using var client = production
            ? fixture.CreateProductionClient()
            : fixture.CreateClient(false);

        using var response = await client.GetAsync("/api/auth/csrf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Equal(production, cookie.Contains("; secure", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("missing", HttpStatusCode.BadRequest)]
    [InlineData("invalid", HttpStatusCode.BadRequest)]
    [InlineData("valid", HttpStatusCode.NoContent)]
    public async Task Logout_ShouldValidateCsrfToken(
        string tokenType,
        HttpStatusCode expectedStatus)
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateClient(false);

        var email = TestData.UniqueEmail();

        using var registration = await PostWithCsrfAsync(
            client,
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var login = await PostWithCsrfAsync(
            client,
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var profile = await client.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        // Obtain a token for the authenticated user.
        var validToken = await GetCsrfTokenAsync(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Delete,
            "/api/auth/login");

        if (tokenType == "valid")
        {
            request.Headers.Add("X-CSRF-TOKEN", validToken);
        }
        else if (tokenType == "invalid")
        {
            request.Headers.Add("X-CSRF-TOKEN", "invalid-token");
        }

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(expectedStatus, response.StatusCode);

        // Verify that rejected requests preserve the session.
        using var currentProfile = await client.GetAsync(
            "/api/auth/login");

        Assert.Equal(
            tokenType == "valid"
                ? HttpStatusCode.Unauthorized
                : HttpStatusCode.OK,
            currentProfile.StatusCode);
    }

    // Retrieves a CSRF token using the current client cookies.
    private static async Task<string> GetCsrfTokenAsync(
        HttpClient client)
    {
        using var response = await client.GetAsync(
            "/api/auth/csrf");

        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        return json.RootElement
            .GetProperty("token")
            .GetString()
            ?? throw new InvalidOperationException(
                "The API did not return a CSRF token.");
    }

    // Sends a POST request with a valid CSRF token.
    private static async Task<HttpResponseMessage> PostWithCsrfAsync(
        HttpClient client,
        string url,
        object data)
    {
        var token = await GetCsrfTokenAsync(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Post, url)
        {
            Content = JsonContent.Create(data)
        };

        request.Headers.Add("X-CSRF-TOKEN", token);

        return await client.SendAsync(request);
    }
}
