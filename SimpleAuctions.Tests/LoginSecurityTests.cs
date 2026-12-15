using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class LoginSecurityTests(AuctionApiFixture fixture)
{
    // A user who is deleted is logged out
    [Fact]
    public async Task DeletedUserIsLoggedOutTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        string email = TestData.UniqueEmail();
        await TestData.RegisterAndLoginAsync(client, email);
        using var before = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        // Delete the user in the database
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var delete = new MySqlCommand("DELETE FROM users WHERE email = @email;", connection);
        delete.Parameters.AddWithValue("@email", email);
        Assert.Equal(1, await delete.ExecuteNonQueryAsync());

        // The old login does not work any more
        using var after = await client.GetAsync("/api/auth/login");
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    // A user who is blocked in the middle of a login is not let in
    [Fact]
    public async Task BlockedDuringLoginTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        string email = TestData.UniqueEmail();
        using var register = await client.PostAsJsonAsync("/api/users", new { email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        // Block the user but do not save yet: the login cannot see it, and has to wait
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var block = new MySqlCommand(
            "UPDATE users SET is_blocked = TRUE WHERE email = @email;", connection, transaction);
        block.Parameters.AddWithValue("@email", email);
        Assert.Equal(1, await block.ExecuteNonQueryAsync());

        var login = client.PostAsJsonAsync("/api/auth/login", new { email, password = TestData.Password });

        // Wait until the login is stopped by the lock
        await using var waiting = new MySqlCommand(
            "SELECT COUNT(*) FROM information_schema.innodb_trx WHERE trx_state = 'LOCK WAIT';",
            connection, transaction);
        var waitingCount = 0;
        for (var i = 0; i < 100 && waitingCount < 1; i++)
        {
            await Task.Delay(100);
            waitingCount = Convert.ToInt32(await waiting.ExecuteScalarAsync());
        }
        Assert.Equal(1, waitingCount);

        // Save the block, now the login must fail
        await transaction.CommitAsync();
        using var response = await login;
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // The API answers 401 and 403, it does not send the user to a login page
    [Fact]
    public async Task NoRedirectToLoginPageTest()
    {
        await fixture.ResetDatabaseAsync();
        using var scope = fixture.Services.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        await context.ChallengeAsync();   // not logged in
        Assert.Equal(401, context.Response.StatusCode);

        await context.ForbidAsync();      // logged in, but not allowed
        Assert.Equal(403, context.Response.StatusCode);
    }
}
