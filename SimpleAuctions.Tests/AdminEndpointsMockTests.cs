using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class AdminEndpointsMockTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task BlockUser_ShouldReturnConflict_WhenRepositoryFailsToBlock()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        var repository = new Mock<IUserRepository>();

        using var client = fixture.CreateClientWithServices(services =>
            services.AddScoped(_ => repository.Object));

        var adminEmail = TestData.UniqueEmail();
        await TestData.RegisterAndLoginAsync(client, adminEmail);

        using var scope = fixture.Services.CreateScope();
        var realAdmin = await scope.ServiceProvider
            .GetRequiredService<UserRepository>()
            .GetByEmail(adminEmail);

        Assert.NotNull(realAdmin);

        var admin = new User(realAdmin.Id, adminEmail, "hash", IsAdmin: true);
        var target = new User(99, "target@example.test", "hash");

        repository.Setup(r => r.GetById(admin.Id)).ReturnsAsync(admin);
        repository.Setup(r => r.GetById(target.Id)).ReturnsAsync(target);
        repository.Setup(r => r.BlockUserAsync(target.Id, admin.Id, "Spam"))
            .ReturnsAsync(false);

        // Act
        using var response = await client.PatchAsJsonAsync(
            $"/api/admin/users/{target.Id}/block",
            new { reason = "Spam" });

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        repository.Verify(
            r => r.BlockUserAsync(target.Id, admin.Id, "Spam"),
            Times.Once);
    }
}