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

        group.MapGet("/mercedes-benz-w128.png", () =>
            Results.File(
                Path.Combine(app.Environment.ContentRootPath, "Database", "sample-images", "mercedes-benz-w128.png"),
                "image/png"));

        group.MapGet("/images/no-image-available.png", () =>
            ServeFile(root, "images/no-image-available.png", "image/png"));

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

        if (contentType.StartsWith("text/html", StringComparison.Ordinal))
        {
            var html = File.ReadAllText(path);

            foreach (var route in new[]
            {
                "/",
                "/account",
                "/profile",
                "/my-auctions",
                "/my-bids",
                "/create-auction",
                "/admin",
                "/navigation.css",
                "/navigation.js"
            })
            {
                var target = route == "/" ? "/app" : "/app" + route;

                html = html.Replace(
                    $"""href="{route}" """.TrimEnd(),
                    $"""href="{target}" """.TrimEnd());

                html = html.Replace(
                    $"""src="{route}" """.TrimEnd(),
                    $"""src="{target}" """.TrimEnd());

                html = html.Replace(
                    $"""location.assign("{route}")""",
                    $"""location.assign("{target}")""");

                html = html.Replace(
                    $"""location.replace("{route}")""",
                    $"""location.replace("{target}")""");
            }

            html = html.Replace(
                "\"/auction/\"",
                "\"/app/auction/\"");

            return Results.Content(html, contentType);
        }

        return Results.File(path, contentType);
    }
}
