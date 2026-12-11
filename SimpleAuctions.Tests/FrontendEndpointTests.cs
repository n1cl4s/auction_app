using System.Net;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class FrontendEndpointTests(AuctionApiFixture fixture)
{
    [Theory]
    [InlineData("/app/account")]
    [InlineData("/app/profile")]
    [InlineData("/app/my-auctions")]
    [InlineData("/app/my-bids")]
    [InlineData("/app/create-auction")]
    [InlineData("/app/auction/1")]
    [InlineData("/app/admin")]
    public async Task FrontendPagesReturnHtml(string route)
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "text/html",
            response.Content.Headers.ContentType?.MediaType);

        var content = await response.Content.ReadAsStringAsync();

        Assert.Contains("<!DOCTYPE html>", content,
            StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/app/navigation.css", "text/css")]
    [InlineData("/app/navigation.js", "application/javascript")]
    public async Task FrontendAssetsAreAvailable(
        string route, string contentType)
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync(route);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            contentType,
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task UnknownFrontendRouteReturnsNotFound()
    {
        using var client = fixture.CreateClient();

        using var response =
            await client.GetAsync("/app/unknown-page");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ExistingApiRootRemainsAvailable()
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/json",
            response.Content.Headers.ContentType?.MediaType);

        var content = await response.Content.ReadAsStringAsync();

        Assert.Contains("Simple Auctions API", content);
    }

    [Fact]
    public async Task HealthEndpointRemainsAvailable()
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task FrontendDoesNotExposeSourceFiles()
    {
        using var client = fixture.CreateClient();

        using var response =
            await client.GetAsync("/app/server.py");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GalleryReturnsResponsiveHtml()
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync("/app");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "text/html",
            response.Content.Headers.ContentType?.MediaType);

        var content = await response.Content.ReadAsStringAsync();

        Assert.Contains("Find your next car", content);
        Assert.Contains("viewport", content);
        Assert.Contains("id=\"gallery\"", content);
        Assert.Contains("id=\"count\"", content);
        Assert.Contains("/app/gallery.js", content);
        Assert.DoesNotContain("pm.sendRequest", content);
        Assert.DoesNotContain("{{#each cars}}", content);
    }

    [Fact]
    public async Task GalleryAcceptsFilterQueryParameters()
    {
        using var client = fixture.CreateClient();

        using var response = await client.GetAsync(
            "/app?search=Volvo&status=active&sort=price&order=asc");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "text/html",
            response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task GalleryScriptIsAvailable()
    {
        using var client = fixture.CreateClient();

        using var response =
            await client.GetAsync("/app/gallery.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/javascript",
            response.Content.Headers.ContentType?.MediaType);
    }
}
