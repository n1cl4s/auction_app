using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Testcontainers.MySql;

namespace SimpleAuctions.Tests;

[CollectionDefinition("Auction API", DisableParallelization = true)]
public sealed class AuctionApiCollection : ICollectionFixture<AuctionApiFixture>
{
    public const string Name = "Auction API";
}

public sealed class AuctionApiFixture : IAsyncLifetime
{
    private readonly MySqlContainer database = new MySqlBuilder("mysql:8.4")
        .WithDatabase("simple_car_auctions")
        .WithUsername("root")
        .WithPassword("test-password")
        .Build();

    private AuctionApiFactory factory = null!;

    // Provides access to services registered in the test application.
    public IServiceProvider Services => factory.Services;

    public async Task InitializeAsync()
    {
        await database.StartAsync();
        factory = new AuctionApiFactory(database.GetConnectionString());

        await using var connection = new MySqlConnection(
            database.GetConnectionString());

        await connection.OpenAsync();

        var schema = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Database", "car-auctions.sql"));

        await using var command = new MySqlCommand(schema, connection);
        await command.ExecuteNonQueryAsync();
    }

    // Creates a client with optional automatic CSRF token handling.
    public HttpClient CreateClient(bool includeCsrfToken = true)
        => factory.CreateClient(includeCsrfToken);

    // Creates a client that uses mocked services.
    public HttpClient CreateClientWithServices(Action<IServiceCollection> configureServices)
    {
        var customFactory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(configureServices));

        return customFactory.CreateDefaultClient(
            new CsrfTokenHandler(),
            new CookieContainerHandler());
    }


    // Creates a client that runs the app in production mode over HTTPS.
    public HttpClient CreateProductionClient() =>
        factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"))
            .CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

            
    // Creates a client that looks for the web files in another folder.
    public HttpClient CreateClientWithContentRoot(string path) =>
        factory.WithWebHostBuilder(builder => builder.UseContentRoot(path))
            .CreateClient();

    public string ConnectionString => database.GetConnectionString();

    public async Task ResetDatabaseAsync()
    {
        // Dispose the existing test application to reset in-memory state.
        await factory.DisposeAsync();

        await using var connection = new MySqlConnection(
            database.GetConnectionString());

        await connection.OpenAsync();

        foreach (var table in new[]
        {
            "audit_logs",
            "buy_now_purchases",
            "auction_images",
            "bids",
            "auctions",
            "users"
        })
        {
            await using var command = new MySqlCommand(
                $"DELETE FROM {table};", connection);

            await command.ExecuteNonQueryAsync();
        }

        // Create an isolated application for the next test.
        factory = new AuctionApiFactory(database.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        await factory.DisposeAsync();
        await database.DisposeAsync();
    }
}

internal sealed class AuctionApiFactory(string connectionString)
    : WebApplicationFactory<Program>
{
    // Enable automatic CSRF handling for existing integration tests.
    public new HttpClient CreateClient()
        => CreateClient(true);

    public HttpClient CreateClient(bool includeCsrfToken)
    {
        if (!includeCsrfToken)
            return base.CreateClient();

        return CreateDefaultClient(
            new CsrfTokenHandler(),
            new CookieContainerHandler());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:AuctionDatabase"] = connectionString
            }));
    }
}
