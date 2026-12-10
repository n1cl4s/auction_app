using System.Reflection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

public sealed class MissingDatabaseTests
{
    private const string ExpectedMessage = "Missing ConnectionStrings:AuctionDatabase.";

    [Fact]
    public void AppDoesNotStartWithoutDatabaseAddress()
    {
        using var factory = new AuctionApiFactory(null!);
        using var app = factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        var error = Assert.Throws<InvalidOperationException>(() => app.CreateClient());

        Assert.Equal(ExpectedMessage, error.Message);
    }

    [Theory]
    [InlineData(typeof(AuctionRepository))]
    [InlineData(typeof(AuctionImageRepository))]
    [InlineData(typeof(AuditLogRepository))]
    [InlineData(typeof(BidRepository))]
    [InlineData(typeof(BuyNowPurchaseRepository))]
    [InlineData(typeof(UserRepository))]
    public void RepositoryNeedsDatabaseAddress(Type repository)
    {
        IConfiguration emptyConfiguration = new ConfigurationBuilder().Build();

        var error = Assert.Throws<TargetInvocationException>(
            () => Activator.CreateInstance(repository, emptyConfiguration));

        var cause = Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(ExpectedMessage, cause.Message);
    }
}
