using SimpleAuctions.Models;
using Microsoft.AspNetCore.Identity;

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class UserAuthenticationTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task RegistrationLoginAndLogoutControlAccessToProfile()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var unauthenticated = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        // Verify that unauthenticated users cannot access admin endpoints
        using var unauthenticatedAdmin = await client.GetAsync("/api/auth/admin");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticatedAdmin.StatusCode);

        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var registrationJson = JsonDocument.Parse(
            await registration.Content.ReadAsStringAsync());

        Assert.Equal(email, registrationJson.RootElement.GetProperty("email").GetString());
        Assert.False(registrationJson.RootElement.TryGetProperty("passwordHash", out _));

        using var badLogin = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = "wrong-password" });
        Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Verify that regular users cannot access admin endpoints
        using var adminAccess = await client.GetAsync("/api/auth/admin");
        Assert.Equal(HttpStatusCode.Forbidden, adminAccess.StatusCode);

        using var profile = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        using var profileJson = JsonDocument.Parse(
            await profile.Content.ReadAsStringAsync());

        Assert.Equal(
            email,
            profileJson.RootElement.GetProperty("user")
                .GetProperty("email").GetString());

        using var logout = await client.DeleteAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using var loggedOut = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.Unauthorized, loggedOut.StatusCode);
    }

    [Fact]
    public async Task AdminUser_ShouldHaveAdminAccess()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        // Grant administrator privileges
        Assert.True(await repository.SetAdminAsync(user.Id, true));

        var updatedUser = await repository.GetById(user.Id);

        Assert.NotNull(updatedUser);
        Assert.True(updatedUser.IsAdmin);

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Act
        using var adminAccess = await client.GetAsync("/api/auth/admin");

        // Assert
        Assert.Equal(HttpStatusCode.OK, adminAccess.StatusCode);
    }

    [Fact]
    public async Task UserWithRevokedAdminRole_ShouldBeForbidden()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        Assert.True(await repository.SetAdminAsync(user.Id, true));

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Verify administrator access before revoking privileges
        using var initialAccess = await client.GetAsync("/api/auth/admin");

        Assert.Equal(HttpStatusCode.OK, initialAccess.StatusCode);

        // Revoke administrator privileges
        Assert.True(await repository.SetAdminAsync(user.Id, false));

        // Act
        using var adminAccess = await client.GetAsync("/api/auth/admin");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, adminAccess.StatusCode);
    }

    [Fact]
    public async Task NewRegisteredUser_ShouldNotBeAdmin()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        // Act
        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        // Assert
        Assert.NotNull(user);
        Assert.False(user.IsAdmin);
    }

    [Fact]
    public async Task Login_ShouldReturnTooManyRequests_AfterFiveAttempts()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        // Act - Perform five failed login attempts
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email, password = "wrong-password" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // Perform the sixth login attempt
        using var blockedLogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = "wrong-password" });

        // Assert
        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            blockedLogin.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldLockAccount_AfterFiveFailedAttempts()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        // Perform five failed login attempts
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email, password = "wrong-password" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // Create a fresh application to isolate rate limiting state
        await using var freshFactory =
            new AuctionApiFactory(fixture.ConnectionString);

        using var freshClient = freshFactory.CreateClient();

        // Act - Attempt to log in with the correct password
        using var login = await freshClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        // Assert - The account should remain locked
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldSucceed_AfterLockoutExpires()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        // Lock the account
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email, password = "wrong-password" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // Verify that the account is locked
        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);
        Assert.Equal(5, user.FailedLoginAttempts);
        Assert.NotNull(user.LockoutEnd);
        Assert.True(user.LockoutEnd.Value > DateTime.UtcNow);

        // Simulate an expired lockout
        await using var connection =
            new MySqlConnection(fixture.ConnectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            UPDATE users
            SET lockout_end =
                DATE_SUB(UTC_TIMESTAMP(6), INTERVAL 1 MINUTE)
            WHERE email = @email;
            """,
            connection);

        command.Parameters.AddWithValue("@email", email);

        await command.ExecuteNonQueryAsync();

        // Create a fresh application to isolate rate limiting state
        await using var freshFactory =
            new AuctionApiFactory(fixture.ConnectionString);

        using var freshClient = freshFactory.CreateClient();

        // Act
        using var login = await freshClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var updatedUser = await repository.GetByEmail(email);

        Assert.NotNull(updatedUser);
        Assert.Equal(0, updatedUser.FailedLoginAttempts);
        Assert.Null(updatedUser.LockoutEnd);
    }

    [Fact]
    public async Task SuccessfulLogin_ShouldResetFailedLoginAttempts()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        // Perform three failed login attempts
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new { email, password = "wrong-password" });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);
        Assert.Equal(3, user.FailedLoginAttempts);

        // Act
        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        // Assert
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var updatedUser = await repository.GetByEmail(email);

        Assert.NotNull(updatedUser);
        Assert.Equal(0, updatedUser.FailedLoginAttempts);
        Assert.Null(updatedUser.LockoutEnd);
    }

    [Fact]
    public async Task Login_ShouldRotateSessionAndInvalidatePreviousSession()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var firstEmail = TestData.UniqueEmail();
        var secondEmail = TestData.UniqueEmail();

        using var firstRegistration = await client.PostAsJsonAsync(
            "/api/users",
            new { email = firstEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, firstRegistration.StatusCode);

        using var secondRegistration = await client.PostAsJsonAsync(
            "/api/users",
            new { email = secondEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, secondRegistration.StatusCode);

        // Authenticate the first user and capture the session cookie.
        using var firstLogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = firstEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, firstLogin.StatusCode);

        var oldCookie = firstLogin.Headers
            .GetValues("Set-Cookie")
            .Single(cookie => cookie.StartsWith(
                "SimpleAuctions.Session=", StringComparison.Ordinal))
            .Split(';')[0];

        // Verify that the captured cookie grants access before rotation.
        using var originalClient = fixture.CreateClient();
        originalClient.DefaultRequestHeaders.Add("Cookie", oldCookie);

        using var originalProfile = await originalClient.GetAsync(
            "/api/auth/login");

        Assert.Equal(HttpStatusCode.OK, originalProfile.StatusCode);

        using var originalJson = JsonDocument.Parse(
            await originalProfile.Content.ReadAsStringAsync());

        Assert.Equal(
            firstEmail,
            originalJson.RootElement.GetProperty("user")
                .GetProperty("email").GetString());

        // Act - Authenticate another user using the same client.
        using var secondLogin = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = secondEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, secondLogin.StatusCode);

        // Verify that the current session belongs to the second user.
        using var newProfile = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, newProfile.StatusCode);

        using var profileJson = JsonDocument.Parse(
            await newProfile.Content.ReadAsStringAsync());

        Assert.Equal(
            secondEmail,
            profileJson.RootElement.GetProperty("user")
                .GetProperty("email").GetString());

        // Assert - The previous session must no longer grant access.
        using var replayClient = fixture.CreateClient();
        replayClient.DefaultRequestHeaders.Add("Cookie", oldCookie);

        using var oldProfile = await replayClient.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.Unauthorized, oldProfile.StatusCode);

        // Verify that a different, non-empty session cookie was issued.
        var newCookie = secondLogin.Headers
            .GetValues("Set-Cookie")
            .Where(cookie => cookie.StartsWith(
                "SimpleAuctions.Session=", StringComparison.Ordinal))
            .Select(cookie => cookie.Split(';')[0])
            .Last(cookie => cookie.Length > "SimpleAuctions.Session=".Length);

        Assert.NotEqual(oldCookie, newCookie);
    }

    
    // A user can see their own profile, not someone else's, and must be logged in
    [Fact]
    public async Task ProfileOnlyForOwnUserTest()
    {
        await fixture.ResetDatabaseAsync();
        using var me = fixture.CreateClient();
        using var other = fixture.CreateClient();
        using var anonymous = fixture.CreateClient();

        // Register myself and read my id from the response
        string myEmail = TestData.UniqueEmail();
        using var register = await me.PostAsJsonAsync("/api/users", new { email = myEmail, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        using var registerJson = JsonDocument.Parse(await register.Content.ReadAsStringAsync());
        int myId = registerJson.RootElement.GetProperty("id").GetInt32();
        using var login = await me.PostAsJsonAsync("/api/auth/login", new { email = myEmail, password = TestData.Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // My own profile: 200 with my email and no password
        using var mine = await me.GetAsync($"/api/users/{myId}");
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        string body = await mine.Content.ReadAsStringAsync();
        Assert.Contains(myEmail, body);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);

        // Another logged in user: 403
        await TestData.RegisterAndLoginAsync(other, TestData.UniqueEmail());
        using var notMine = await other.GetAsync($"/api/users/{myId}");
        Assert.Equal(HttpStatusCode.Forbidden, notMine.StatusCode);

        // Not logged in: 401
        using var notLoggedIn = await anonymous.GetAsync($"/api/users/{myId}");
        Assert.Equal(HttpStatusCode.Unauthorized, notLoggedIn.StatusCode);
    }

    
    // Registration is rejected for a used email (409) and for invalid input (400)
    [Theory]
    [InlineData("not-an-email", "TestPassword123!")]
    [InlineData("", "TestPassword123!")]
    [InlineData("valid@example.test", "")]
    public async Task RegistrationRejectedTest(string badEmail, string badPassword)
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        // First registration works
        string email = TestData.UniqueEmail();
        using var first = await client.PostAsJsonAsync("/api/users", new { email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Same email again: 409
        using var again = await client.PostAsJsonAsync("/api/users", new { email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        // Invalid email or empty password: 400
        using var invalid = await client.PostAsJsonAsync("/api/users", new { email = badEmail, password = badPassword });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    
    // Login is rejected for empty fields (400) and for an unknown user (401)
    [Fact]
    public async Task LoginRejectedTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        // Empty email: 400
        using var noEmail = await client.PostAsJsonAsync("/api/auth/login", new { email = "", password = TestData.Password });
        Assert.Equal(HttpStatusCode.BadRequest, noEmail.StatusCode);

        // Empty password: 400
        using var noPassword = await client.PostAsJsonAsync("/api/auth/login", new { email = TestData.UniqueEmail(), password = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noPassword.StatusCode);

        // Email that is not registered: 401
        using var unknown = await client.PostAsJsonAsync("/api/auth/login", new { email = TestData.UniqueEmail(), password = TestData.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);

        // Still not logged in afterwards
        using var mine = await client.GetAsync("/api/auctions/mine");
        Assert.Equal(HttpStatusCode.Unauthorized, mine.StatusCode);
    }

    [Fact]
    public async Task Registration_ShouldStoreHashedPassword()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();
        var password = TestData.Password;

        // Act
        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var hasher = scope.ServiceProvider
            .GetRequiredService<IPasswordHasher<User>>();

        var user = await repository.GetByEmail(email);

        // Assert
        Assert.NotNull(user);
        Assert.False(string.IsNullOrWhiteSpace(user.PasswordHash));
        Assert.NotEqual(password, user.PasswordHash);

        Assert.NotEqual(
            PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(
                user, user.PasswordHash, password));

        Assert.Equal(
            PasswordVerificationResult.Failed,
            hasher.VerifyHashedPassword(
                user, user.PasswordHash, "wrong-password"));
    }


    [Fact]
    public async Task LoginAndProfile_ShouldNotExposeSensitiveData()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();
        var password = TestData.Password;

        // Register user
        using var registration = await client.PostAsJsonAsync(
            "/api/users", new { email, password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var registrationJson = JsonDocument.Parse(
            await registration.Content.ReadAsStringAsync());

        var userId = registrationJson.RootElement
            .GetProperty("id").GetInt32();

        AssertSafeUserData(registrationJson.RootElement);

        // Log in
        using var login = await client.PostAsJsonAsync(
            "/api/auth/login", new { email, password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var loginJson = JsonDocument.Parse(
            await login.Content.ReadAsStringAsync());

        AssertSafeUserData(
            loginJson.RootElement.GetProperty("user"));

        // Retrieve authenticated user
        using var session = await client.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.OK, session.StatusCode);

        using var sessionJson = JsonDocument.Parse(
            await session.Content.ReadAsStringAsync());

        AssertSafeUserData(
            sessionJson.RootElement.GetProperty("user"));

        // Retrieve own profile
        using var profile = await client.GetAsync(
            $"/api/users/{userId}");

        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        using var profileJson = JsonDocument.Parse(
            await profile.Content.ReadAsStringAsync());

        AssertSafeUserData(profileJson.RootElement);

        void AssertSafeUserData(JsonElement user)
        {
            Assert.Equal(userId, user.GetProperty("id").GetInt32());
            Assert.Equal(email, user.GetProperty("email").GetString());

            var properties = user.EnumerateObject()
                .Select(property => property.Name)
                .OrderBy(name => name)
                .ToArray();

            Assert.Equal(new[] { "email", "id" }, properties);
        }
    }


    [Fact]
    public async Task BlockedUser_ShouldNotAccessOwnProfile()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var userClient = fixture.CreateClient();
        using var adminClient = fixture.CreateClient();

        var userEmail = TestData.UniqueEmail();
        var adminEmail = TestData.UniqueEmail();

        await TestData.RegisterAndLoginAsync(
            userClient, userEmail);

        await TestData.RegisterAndLoginAsync(
            adminClient, adminEmail);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(userEmail);
        var admin = await repository.GetByEmail(adminEmail);

        Assert.NotNull(user);
        Assert.NotNull(admin);

        Assert.True(
            await repository.SetAdminAsync(admin.Id, true));

        // Verify profile access before blocking.
        using var initialProfile = await userClient.GetAsync(
            $"/api/users/{user.Id}");

        Assert.Equal(HttpStatusCode.OK, initialProfile.StatusCode);

        // Block the user and revoke the existing session.
        Assert.True(await repository.BlockUserAsync(
            user.Id, admin.Id, "Account protection regression test."));

        // Act - Attempt to access the profile with the old session.
        using var blockedProfile = await userClient.GetAsync(
            $"/api/users/{user.Id}");

        // Assert
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            blockedProfile.StatusCode);

        var body = await blockedProfile.Content.ReadAsStringAsync();

        Assert.DoesNotContain(userEmail, body);
    }

}
