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

    [Fact]
    public async Task AdminBlockingUser_ShouldCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        const string reason = "Violation of auction rules.";

        using var adminRegistration =
            await adminClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            adminRegistration.StatusCode);

        using var userRegistration =
            await userClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = userEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(
            await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin =
            await adminClient.PostAsJsonAsync(
                "/api/auth/login",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        // Act - Block the user
        using var blockResponse =
            await adminClient.PatchAsJsonAsync(
                $"/api/admin/users/{user.Id}/block",
                new { reason });

        Assert.Equal(
            HttpStatusCode.NoContent,
            blockResponse.StatusCode);

        // Assert - Verify that the blocking event was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE event_type = 'USER_BLOCKED'
                AND actor_user_id = @adminId
                AND target_user_id = @userId
                AND details = @reason;
            """,
            connection);

        command.Parameters.AddWithValue("@adminId", admin.Id);
        command.Parameters.AddWithValue("@userId", user.Id);
        command.Parameters.AddWithValue("@reason", reason);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }

    [Fact]
    public async Task AdminUnblockingUser_ShouldCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration =
            await adminClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            adminRegistration.StatusCode);

        using var userRegistration =
            await userClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = userEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(
            await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin =
            await adminClient.PostAsJsonAsync(
                "/api/auth/login",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        // Block the user before attempting to unblock the account
        using var blockResponse =
            await adminClient.PatchAsJsonAsync(
                $"/api/admin/users/{user.Id}/block",
                new
                {
                    reason = "Violation of auction rules."
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            blockResponse.StatusCode);

        // Act - Unblock the user
        using var unblockResponse =
            await adminClient.PatchAsync(
                $"/api/admin/users/{user.Id}/unblock",
                null);

        Assert.Equal(
            HttpStatusCode.NoContent,
            unblockResponse.StatusCode);

        // Verify that the user is no longer blocked
        var updatedUser = await repository.GetById(user.Id);

        Assert.NotNull(updatedUser);
        Assert.False(updatedUser.IsBlocked);

        // Assert - Verify that the unblocking event was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE event_type = 'USER_UNBLOCKED'
                AND actor_user_id = @adminId
                AND target_user_id = @userId
                AND details = @details;
            """,
            connection);

        command.Parameters.AddWithValue("@adminId", admin.Id);
        command.Parameters.AddWithValue("@userId", user.Id);
        command.Parameters.AddWithValue(
            "@details",
            "Account unblocked by administrator.");

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }

    [Fact]
    public async Task RevokedSession_ShouldCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration =
            await adminClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            adminRegistration.StatusCode);

        using var userRegistration =
            await userClient.PostAsJsonAsync(
                "/api/users",
                new
                {
                    email = userEmail,
                    password = TestData.Password
                });

        Assert.Equal(
            HttpStatusCode.Created,
            userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(
            await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin =
            await adminClient.PostAsJsonAsync(
                "/api/auth/login",
                new
                {
                    email = adminEmail,
                    password = TestData.Password
                });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var userLogin =
            await userClient.PostAsJsonAsync(
                "/api/auth/login",
                new
                {
                    email = userEmail,
                    password = TestData.Password
                });

        Assert.Equal(HttpStatusCode.OK, userLogin.StatusCode);

        // Block the user to invalidate the existing session
        using var blockResponse =
            await adminClient.PatchAsJsonAsync(
                $"/api/admin/users/{user.Id}/block",
                new
                {
                    reason = "Violation of auction rules."
                });

        Assert.Equal(
            HttpStatusCode.NoContent,
            blockResponse.StatusCode);

        // Unblock the account without restoring the old session
        using var unblockResponse =
            await adminClient.PatchAsync(
                $"/api/admin/users/{user.Id}/unblock",
                null);

        Assert.Equal(
            HttpStatusCode.NoContent,
            unblockResponse.StatusCode);

        // Act - Attempt to reuse the revoked session
        using var profile =
            await userClient.GetAsync("/api/auth/login");

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            profile.StatusCode);

        // Assert - Verify that the revoked session was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE event_type = 'SESSION_REVOKED'
                AND actor_user_id IS NULL
                AND target_user_id = @userId
                AND details = 'Session version mismatch.';
            """,
            connection);

        command.Parameters.AddWithValue("@userId", user.Id);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }


    [Fact]
    public async Task Logout_ShouldCreateAuditLog()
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

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Act - Log out the authenticated user
        using var logout = await client.DeleteAsync(
            "/api/auth/login");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        // Verify that the session is no longer authenticated
        using var profile = await client.GetAsync(
            "/api/auth/login");

        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);

        // Assert - Verify that the logout was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE event_type = 'LOGOUT'
                AND actor_user_id = @userId
                AND target_user_id IS NULL
                AND details IS NULL;
            """,
            connection);

        command.Parameters.AddWithValue("@userId", user.Id);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(1L, count);
    }

    [Fact]
    public async Task UnauthenticatedLogout_ShouldNotCreateAuditLog()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var client = fixture.CreateClient();

        // Act - Log out without an authenticated session
        using var logout = await client.DeleteAsync(
            "/api/auth/login");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        // Assert - Verify that no logout event was recorded
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM audit_logs
            WHERE event_type = 'LOGOUT';
            """,
            connection);

        var count = Convert.ToInt64(
            await command.ExecuteScalarAsync());

        Assert.Equal(0L, count);
    }
}
