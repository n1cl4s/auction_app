using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class AdminUserManagementTests(AuctionApiFixture fixture)
{
    [Fact]
    public async Task Admin_ShouldBeAbleToBlockUser()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, adminRegistration.StatusCode);

        using var userRegistration = await userClient.PostAsJsonAsync(
            "/api/users",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var userLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, userLogin.StatusCode);

        // Act - Block the user
        using var blockResponse = await adminClient.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/block",
            new { reason = "Violation of auction rules." });

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, blockResponse.StatusCode);

        var blockedUser = await repository.GetById(user.Id);

        Assert.NotNull(blockedUser);
        Assert.True(blockedUser.IsBlocked);
        Assert.NotNull(blockedUser.BlockedAt);
        Assert.Equal(admin.Id, blockedUser.BlockedBy);
        Assert.Equal("Violation of auction rules.", blockedUser.BlockReason);

        // Verify that the existing session is denied access
        using var profile = await userClient.GetAsync("/api/auth/login");

        Assert.Equal(HttpStatusCode.Unauthorized, profile.StatusCode);

        // Verify that blocked users cannot log in again
        using var blockedLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, blockedLogin.StatusCode);
    }

    [Fact]
    public async Task RegularUser_ShouldNotBeAbleToBlockUsers()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var user = await repository.GetByEmail(email);

        Assert.NotNull(user);

        // Act
        using var response = await client.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/block",
            new { reason = "Unauthorized action." });

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var updatedUser = await repository.GetById(user.Id);

        Assert.NotNull(updatedUser);
        Assert.False(updatedUser.IsBlocked);
    }

    [Fact]
    public async Task Admin_ShouldBeAbleToUnblockUser()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, adminRegistration.StatusCode);

        using var userRegistration = await userClient.PostAsJsonAsync(
            "/api/users",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        // Block the user
        using var blockResponse = await adminClient.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/block",
            new { reason = "Violation of auction rules." });

        Assert.Equal(HttpStatusCode.NoContent, blockResponse.StatusCode);

        // Verify that the blocked user cannot log in
        using var blockedLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Unauthorized, blockedLogin.StatusCode);

        // Act - Unblock the user
        using var unblockResponse = await adminClient.PatchAsync(
            $"/api/admin/users/{user.Id}/unblock", null);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, unblockResponse.StatusCode);

        var updatedUser = await repository.GetById(user.Id);

        Assert.NotNull(updatedUser);
        Assert.False(updatedUser.IsBlocked);
        Assert.Null(updatedUser.BlockedAt);
        Assert.Null(updatedUser.BlockedBy);
        Assert.Null(updatedUser.BlockReason);

        // Verify that the user can log in again
        using var login = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Admin_ShouldBeAbleToListUsers()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration = await client.PostAsJsonAsync(
            "/api/users",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, adminRegistration.StatusCode);

        using var userRegistration = await client.PostAsJsonAsync(
            "/api/users",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);

        Assert.NotNull(admin);
        Assert.True(await repository.SetAdminAsync(admin.Id, true));

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Act
        using var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var users = json.RootElement.EnumerateArray().ToArray();

        Assert.Equal(2, users.Length);

        Assert.Contains(users, user =>
            user.GetProperty("email").GetString() == adminEmail &&
            user.GetProperty("isAdmin").GetBoolean());

        Assert.Contains(users, user =>
            user.GetProperty("email").GetString() == userEmail &&
            !user.GetProperty("isAdmin").GetBoolean());

        // Verify that sensitive password information is not exposed
        foreach (var user in users)
        {
            Assert.False(user.TryGetProperty("passwordHash", out _));
            Assert.False(user.TryGetProperty("password", out _));
            Assert.False(user.GetProperty("isBlocked").GetBoolean());
        }
    }

    [Fact]
    public async Task RegularUser_ShouldNotBeAbleToListUsers()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        var email = TestData.UniqueEmail();

        using var registration = await client.PostAsJsonAsync(
            "/api/users",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        using var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { email, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        // Act
        using var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UnauthenticatedUser_ShouldNotBeAbleToListUsers()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/admin/users");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task BlockedUser_ShouldNotBeAbleToCreateAuction()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, adminRegistration.StatusCode);

        using var userRegistration = await userClient.PostAsJsonAsync(
            "/api/users",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);

        Assert.True(await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var userLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, userLogin.StatusCode);

        var auction = new
        {
            name = "Volvo V70",
            carModel = "Volvo V70",
            modelYear = 2015,
            mileageKm = 120000,
            transmission = "Automatic",
            fuelType = "Petrol",
            description = "Test auction",
            color = "Black",
            startingPrice = 10000,
            buyNowPrice = 50000,
            endTime = DateTimeOffset.UtcNow.AddDays(7)
        };

        // Verify that the user can create an auction before being blocked
        using var initialAuction = await userClient.PostAsJsonAsync(
            "/api/auctions", auction);

        Assert.Equal(HttpStatusCode.Created, initialAuction.StatusCode);

        // Obtain a valid CSRF token before the session is revoked.
        using var tokenResponse = await userClient.GetAsync("/api/auth/csrf");
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);

        using var tokenJson = JsonDocument.Parse(
            await tokenResponse.Content.ReadAsStringAsync());

        var csrfToken = tokenJson.RootElement.GetProperty("token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(csrfToken));

        // Block the authenticated user
        using var blockResponse = await adminClient.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/block",
            new { reason = "Violation of auction rules." });

        Assert.Equal(HttpStatusCode.NoContent, blockResponse.StatusCode);

        // Act - Send the auction request with the original session and token.
        // An explicit token prevents the test handler from fetching a new one.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auctions")
        {
            Content = JsonContent.Create(auction)
        };

        request.Headers.Add("X-CSRF-TOKEN", csrfToken!);

        using var response = await userClient.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UnblockedUser_ShouldNotBeAbleToReuseOldSession()
    {
        // Arrange
        await fixture.ResetDatabaseAsync();

        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();

        var adminEmail = TestData.UniqueEmail();
        var userEmail = TestData.UniqueEmail();

        using var adminRegistration = await adminClient.PostAsJsonAsync(
            "/api/users",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, adminRegistration.StatusCode);

        using var userRegistration = await userClient.PostAsJsonAsync(
            "/api/users",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.Created, userRegistration.StatusCode);

        using var scope = fixture.Services.CreateScope();

        var repository = scope.ServiceProvider
            .GetRequiredService<UserRepository>();

        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);

        Assert.NotNull(admin);
        Assert.NotNull(user);
        Assert.True(await repository.SetAdminAsync(admin.Id, true));

        using var adminLogin = await adminClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = adminEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        using var userLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, userLogin.StatusCode);

        using var initialProfile = await userClient.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, initialProfile.StatusCode);

        // Block and unblock the user without accessing the old session.
        using var blockResponse = await adminClient.PatchAsJsonAsync(
            $"/api/admin/users/{user.Id}/block",
            new { reason = "Violation of auction rules." });

        Assert.Equal(HttpStatusCode.NoContent, blockResponse.StatusCode);

        using var unblockResponse = await adminClient.PatchAsync(
            $"/api/admin/users/{user.Id}/unblock", null);

        Assert.Equal(HttpStatusCode.NoContent, unblockResponse.StatusCode);

        // Act - Attempt to reuse the original session after unblocking.
        using var oldSession = await userClient.GetAsync("/api/auth/login");

        // Assert - The old session must remain invalid.
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);

        // Verify that a new login restores access.
        using var newLogin = await userClient.PostAsJsonAsync(
            "/api/auth/login",
            new { email = userEmail, password = TestData.Password });

        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        using var newProfile = await userClient.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, newProfile.StatusCode);
    }


    // Block and unblock give the right error codes for wrong input and wrong state
    [Fact]
    public async Task AdminBlockErrorsTest()
    {
        await fixture.ResetDatabaseAsync();
        using var adminClient = fixture.CreateClient();
        using var userClient = fixture.CreateClient();
        using var anonymous = fixture.CreateClient();

        // Admin and a normal user, both logged in
        string adminEmail = TestData.UniqueEmail();
        string userEmail = TestData.UniqueEmail();
        using (var r = await adminClient.PostAsJsonAsync("/api/users", new { email = adminEmail, password = TestData.Password }))
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        await TestData.RegisterAndLoginAsync(userClient, userEmail);
        using var scope = fixture.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<UserRepository>();
        var admin = await repository.GetByEmail(adminEmail);
        var user = await repository.GetByEmail(userEmail);
        Assert.NotNull(admin);
        Assert.NotNull(user);
        Assert.True(await repository.SetAdminAsync(admin.Id, true));
        using (var r = await adminClient.PostAsJsonAsync("/api/auth/login", new { email = adminEmail, password = TestData.Password }))
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        // Not logged in: 401. Normal user: 403
        using var noLogin = await anonymous.PatchAsJsonAsync($"/api/admin/users/{user.Id}/block", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.Unauthorized, noLogin.StatusCode);
        using var notAdmin = await userClient.PatchAsync($"/api/admin/users/{admin.Id}/unblock", null);
        Assert.Equal(HttpStatusCode.Forbidden, notAdmin.StatusCode);

        using var noLoginUnblock = await anonymous.PatchAsync($"/api/admin/users/{user.Id}/unblock", null);
        Assert.Equal(HttpStatusCode.Unauthorized, noLoginUnblock.StatusCode);

        // Empty reason: 400. User that does not exist: 404
        using var noReason = await adminClient.PatchAsJsonAsync($"/api/admin/users/{user.Id}/block", new { reason = "" });
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using var missing = await adminClient.PatchAsJsonAsync("/api/admin/users/99999/block", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var missingUnblock = await adminClient.PatchAsync("/api/admin/users/99999/unblock", null);
        Assert.Equal(HttpStatusCode.NotFound, missingUnblock.StatusCode);

        // Unblock a user that is not blocked: 409
        using var notBlocked = await adminClient.PatchAsync($"/api/admin/users/{user.Id}/unblock", null);
        Assert.Equal(HttpStatusCode.Conflict, notBlocked.StatusCode);

        // The repository says no too, even without the checks in the endpoint
        Assert.False(await repository.UnblockUserAsync(user.Id, admin.Id));        // not blocked
        Assert.False(await repository.BlockUserAsync(admin.Id, user.Id, "Spam"));  // not an admin

        // Block works once, the second time: 409
        using var block = await adminClient.PatchAsJsonAsync($"/api/admin/users/{user.Id}/block", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);
        using var blockAgain = await adminClient.PatchAsJsonAsync($"/api/admin/users/{user.Id}/block", new { reason = "Spam" });
        Assert.Equal(HttpStatusCode.Conflict, blockAgain.StatusCode);
        Assert.Contains("already blocked", await blockAgain.Content.ReadAsStringAsync());

        // The list shows who blocked the user and why
        var users = await adminClient.GetFromJsonAsync<JsonElement>("/api/admin/users");
        var blocked = users.EnumerateArray().Single(u => u.GetProperty("id").GetInt32() == user.Id);
        Assert.Equal(admin.Id, blocked.GetProperty("blockedBy").GetInt32());
        Assert.Equal("Spam", blocked.GetProperty("blockReason").GetString());
        Assert.NotNull(blocked.GetProperty("blockedAt").GetString());
    }

}
