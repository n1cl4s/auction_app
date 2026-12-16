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
    [InlineData("/app/mercedes-benz-w128.png", "image/png")]
    [InlineData("/app/images/no-image-available.png", "image/png")]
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

    [Fact]
    public async Task GalleryFiltersUseFrontendRoute()
    {
        using var client = fixture.CreateClient();

        var content = await client.GetStringAsync("/app");

        Assert.Contains("action=\"/app\"", content);
        Assert.DoesNotContain("action=\"/\"", content);
        Assert.Contains("class=\"filter-reset\" href=\"/app\"", content);
    }

    [Theory]
    [InlineData("/app/account")]
    [InlineData("/app/profile")]
    [InlineData("/app/my-auctions")]
    [InlineData("/app/my-bids")]
    [InlineData("/app/create-auction")]
    [InlineData("/app/auction/1")]
    [InlineData("/app/admin")]
    public async Task FrontendPagesUseCorrectHomeLink(string route)
    {
        using var client = fixture.CreateClient();

        var content = await client.GetStringAsync(route);

        Assert.Contains("href=\"/app\"", content);
        Assert.DoesNotContain("href=\"/\"", content);
    }

    [Fact]
    public async Task NavigationSupportsFrontendBasePath()
    {
        using var client = fixture.CreateClient();

        var content = await client.GetStringAsync(
            "/app/navigation.js");

        Assert.Contains("function frontendPath(", content);
    }

    // A missing web file gives 404, not a server error
    [Fact]
    public async Task MissingFrontendFileReturnsNotFound()
    {
        var emptyFolder = Directory.CreateTempSubdirectory();
        using var client = fixture.CreateClientWithContentRoot(emptyFolder.FullName);

        using var response = await client.GetAsync("/app");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
