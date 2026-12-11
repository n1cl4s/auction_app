using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class FrontendSecurityTests(AuctionApiFixture fixture)
{
    [Theory]
    [InlineData("/app")]
    [InlineData("/app/account")]
    [InlineData("/app/navigation.js")]
    [InlineData("/app/gallery.js")]
    public async Task FrontendIsAvailableInProduction(string route)
    {
        using var client = fixture.CreateProductionClient();

        using var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/auctions/mine")]
    [InlineData("/api/auctions/bidded")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/auth/login")]
    public async Task ProtectedApiRejectsAnonymousFrontendVisitors(
        string route)
    {
        using var client = fixture.CreateProductionClient();

        using var page = await client.GetAsync("/app");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        using var response = await client.GetAsync(route);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            response.StatusCode);
    }

    [Theory]
    [InlineData("/app/server.py")]
    [InlineData("/app/auth_proxy.py")]
    [InlineData("/app/.env.manual")]
    [InlineData("/app/appsettings.json")]
    [InlineData("/app/tests/test_ui.py")]
    public async Task FrontendDoesNotExposePrivateFiles(string route)
    {
        using var client = fixture.CreateProductionClient();

        using var response = await client.GetAsync(route);

        Assert.Equal(
            HttpStatusCode.NotFound,
            response.StatusCode);
    }

    [Fact]
    public async Task ProductionFrontendRequiresCsrfForRegistration()
    {
        using var client = fixture.CreateProductionClient();

        using var page = await client.GetAsync("/app/account");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        using var response = await client.PostAsJsonAsync(
            "/api/users",
            new
            {
                email = TestData.UniqueEmail(),
                password = TestData.Password
            });

        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);
    }

    [Fact]
    public async Task ProductionFrontendSupportsSecureLoginAndLogout()
    {
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateProductionClient();

        using var page = await client.GetAsync("/app/account");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        var credentials = new
        {
            email = TestData.UniqueEmail(),
            password = TestData.Password
        };

        using var registration = await PostWithCsrfAsync(
            client, "/api/users", credentials);

        Assert.Equal(
            HttpStatusCode.Created,
            registration.StatusCode);

        using var login = await PostWithCsrfAsync(
            client, "/api/auth/login", credentials);

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var cookie = login.Headers.GetValues("Set-Cookie")
            .Last(value => value.StartsWith(
                "SimpleAuctions.Session=",
                StringComparison.Ordinal));

        Assert.Contains(
            "; secure", cookie,
            StringComparison.OrdinalIgnoreCase);

        Assert.Contains(
            "; httponly", cookie,
            StringComparison.OrdinalIgnoreCase);

        Assert.Contains(
            "samesite=strict", cookie,
            StringComparison.OrdinalIgnoreCase);

        using var session = await client.GetAsync(
            "/api/auth/login");

        Assert.Equal(HttpStatusCode.OK, session.StatusCode);

        using var admin = await client.GetAsync(
            "/api/admin/users");

        Assert.Equal(HttpStatusCode.Forbidden, admin.StatusCode);

        var token = await GetCsrfTokenAsync(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Delete, "/api/auth/login");

        request.Headers.Add("X-CSRF-TOKEN", token);

        using var logout = await client.SendAsync(request);

        Assert.Equal(
            HttpStatusCode.NoContent,
            logout.StatusCode);

        using var loggedOut = await client.GetAsync(
            "/api/auth/login");

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            loggedOut.StatusCode);
    }

    private static async Task<string> GetCsrfTokenAsync(
        HttpClient client)
    {
        using var response = await client.GetAsync(
            "/api/auth/csrf");

        response.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        return json.RootElement.GetProperty("token")
            .GetString()
            ?? throw new InvalidOperationException(
                "Missing CSRF token.");
    }

    private static async Task<HttpResponseMessage> PostWithCsrfAsync(
        HttpClient client,
        string route,
        object data)
    {
        var token = await GetCsrfTokenAsync(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Post, route)
        {
            Content = JsonContent.Create(data)
        };

        request.Headers.Add("X-CSRF-TOKEN", token);

        return await client.SendAsync(request);
    }
}
