
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class AuditLoggingTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task SuccessfulLogin_ShouldCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        // Act
        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Assert - Verify that the login was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE actor_user_id = @userId
                AND event_type = 'LOGIN_SUCCEEDED';
            """,
            connection);

        command.Parameters.AddWithValue("@userId", user.Id);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }

    [Fact]
    public async Task FailedLogin_ShouldCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        // Act
        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = "WrongPassword123!" });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        // Assert - Verify that the failed login was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE target_user_id = @userId
                AND event_type = 'LOGIN_FAILED';
            """,
            connection);

        command.Parameters.AddWithValue("@userId", user.Id);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }

    [Fact]
    public async Task AccountLockout_ShouldCreateAuditLogOnlyOnce()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        // Act - Trigger account lockout after five failed attempts
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using var login = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email, password = "WrongPassword123!" });

            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }

        // Verify that the account is temporarily locked
        var lockedUser = await repository.GetById(user.Id);

        Assert.NotNull(lockedUser);
        Assert.Equal(5, lockedUser.FailedLoginAttempts);
        Assert.NotNull(lockedUser.LockoutEnd);
        Assert.True(lockedUser.LockoutEnd.Value > DateTime.UtcNow);

        // Use a separate application instance to isolate rate limiting
        await using var factory =
            new AuctionApiFactory(fixture.ConnectionString);

        using var secondClient = factory.CreateClient();

        // Attempt to access an already locked account
        using var lockedLogin = await secondClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, lockedLogin.StatusCode);

        // Assert - Verify that the lockout was recorded exactly once
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE target_user_id = @userId
                AND event_type = 'ACCOUNT_LOCKED';
            """,
            connection);

        command.Parameters.AddWithValue("@userId", user.Id);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }
}
