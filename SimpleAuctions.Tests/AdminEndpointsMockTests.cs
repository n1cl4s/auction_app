using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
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

    // Mocks UnblockUserAsync to return false, and checks that endpoint responde with a 409 conflict.
    [Fact]
    public async Task UnblockUser_ShouldReturnConflict_WhenRepositoryFailsToUnblock()
    {
        // Arrange
        var (client, repository, admin) = await CreateAdminClientAsync();
        using var _ = client;

        var target = new User(99, "target@example.test", "hash", IsBlocked: true);

        repository.Setup(r => r.GetById(target.Id)).ReturnsAsync(target);
        repository.Setup(r => r.UnblockUserAsync(target.Id, admin.Id))
            .ReturnsAsync(false);

        // Act
        using var response = await client.PatchAsync(
            $"/api/admin/users/{target.Id}/unblock", null);

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        repository.Verify(
            r => r.UnblockUserAsync(target.Id, admin.Id),
            Times.Once);
    }

    // Admins shall not be able to block other admins. Checks 403 and that nothing gets blocked.
    [Fact]
    public async Task BlockUser_ShouldReturnForbidden_WhenTargetIsAdmin()
    {
        // Arrange
        var (client, repository, admin) = await CreateAdminClientAsync();
        using var _ = client;

        var otherAdmin = new User(99, "other-admin@example.test", "hash", IsAdmin: true);

        repository.Setup(r => r.GetById(otherAdmin.Id)).ReturnsAsync(otherAdmin);

        // Act
        using var response = await client.PatchAsJsonAsync(
            $"/api/admin/users/{otherAdmin.Id}/block",
            new { reason = "Spam" });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        repository.Verify(
            r => r.BlockUserAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);
    }
    // If admin tries to block a non-existing user, a 404 error should be returned.

    [Fact]
    public async Task
    BlockUser_ShouldReturnNotFound_WhenUserDoesNotExist()
    {
        // Arrange
        var (client, repository, _) = await
        CreateAdminClientAsync();
        using var __ = client;

        const int missingUserId = 99;

        repository.Setup(r => r.GetById(missingUserId))
            .ReturnsAsync((User?)null);

        // Act
        using var response = await client.PatchAsJsonAsync(
            $"/api/admin/users/{missingUserId}/block",
            new { reason = "Spam " });

        // Assert
        Assert.Equal(HttpStatusCode.NotFound,
        response.StatusCode);

        repository.Verify(
            r => r.BlockUserAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);

    }

    // Logs in as regular user and mocks the repository so they gets treated as an admin
    private async Task<(HttpClient Client, Mock<IUserRepository> Repository, User Admin)> CreateAdminClientAsync()
    {
        await fixture.ResetDatabaseAsync();

        var repository = new Mock<IUserRepository>();

        var client = fixture.CreateClientWithServices(services =>
            services.AddScoped(_ => repository.Object));

        var adminEmail = TestData.UniqueEmail();
        await TestData.RegisterAndLoginAsync(client, adminEmail);

        using var scope = fixture.Services.CreateScope();
        var realAdmin = await scope.ServiceProvider
            .GetRequiredService<UserRepository>()
            .GetByEmail(adminEmail);

        Assert.NotNull(realAdmin);

        var admin = new User(realAdmin.Id, adminEmail, "hash", IsAdmin: true);
        repository.Setup(r => r.GetById(admin.Id)).ReturnsAsync(admin);

        return (client, repository, admin);
    }
}
