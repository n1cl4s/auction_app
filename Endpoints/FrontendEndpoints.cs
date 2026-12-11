namespace SimpleAuctions.Endpoints;

public static class FrontendEndpoints
{
    public static void MapFrontendEndpoints(this WebApplication app)
    {
        var root = Path.Combine(
            app.Environment.ContentRootPath,
            "prototypes",
            "auction-ui");

        var group = app.MapGroup("/app");

        app.MapGet("/app", () =>
            ServeFile(root, "gallery.html"));

        group.MapGet("/gallery.js", () =>
            ServeFile(root, "gallery.js", "application/javascript"));

        group.MapGet("/account", () =>
            ServeFile(root, "auth.html"));

        group.MapGet("/profile", () =>
            ServeFile(root, "profile.html"));

        group.MapGet("/my-auctions", () =>
            ServeFile(root, "my-auctions.html"));

        group.MapGet("/my-bids", () =>
            ServeFile(root, "my-auctions.html"));

        group.MapGet("/create-auction", () =>
            ServeFile(root, "create-auction.html"));

        group.MapGet("/auction/{id:int}", (int id) =>
            ServeFile(root, "auction.html"));

        group.MapGet("/admin", () =>
            ServeFile(root, "admin.html"));

        group.MapGet("/navigation.css", () =>
            ServeFile(root, "navigation.css", "text/css"));

        group.MapGet("/navigation.js", () =>
            ServeFile(root, "navigation.js", "application/javascript"));
    }

    private static IResult ServeFile(
        string root,
        string filename,
        string contentType = "text/html; charset=utf-8")
    {
        var path = Path.Combine(root, filename);

        if (!File.Exists(path))
        {
            return Results.NotFound();
        }

        return Results.File(path, contentType);
    }
}
