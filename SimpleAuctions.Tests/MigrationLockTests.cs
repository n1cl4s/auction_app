using MySqlConnector;
using SimpleAuctions.Database;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class MigrationLockTests(AuctionApiFixture fixture)
{
    // The migration stops if it cannot get the lock
    [Fact]
    public async Task MigrationStopsWithoutLockTest()
    {
        await fixture.ResetDatabaseAsync();
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        // Take the lock before the migration
        await using var takeLock = new MySqlCommand(
            "SELECT GET_LOCK(CONCAT('migrate:', SHA2(DATABASE(), 224)), 0);", connection);
        Assert.Equal(1, Convert.ToInt32(await takeLock.ExecuteScalarAsync()));

        // The migration waits 0 seconds and gives up
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DatabaseMigrator.MigrateAsync(fixture.ConnectionString, 0));
        Assert.Equal("Could not acquire the database migration lock.", error.Message);

        // Release the lock, now the migration works
        await using var releaseLock = new MySqlCommand(
            "SELECT RELEASE_LOCK(CONCAT('migrate:', SHA2(DATABASE(), 224)));", connection);
        Assert.Equal(1, Convert.ToInt32(await releaseLock.ExecuteScalarAsync()));
        await DatabaseMigrator.MigrateAsync(fixture.ConnectionString, 0);
    }

    
    // If the migration breaks, the error is not hidden
    [Fact]
    public async Task BrokenMigrationGivesErrorTest()
    {
        await fixture.ResetDatabaseAsync();
        await using var connection = new MySqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        // A database where users is a view, so no columns can be added to it
        await using var create = new MySqlCommand(
            "DROP DATABASE IF EXISTS broken; CREATE DATABASE broken; CREATE VIEW broken.users AS SELECT 1 AS id;",
            connection);
        await create.ExecuteNonQueryAsync();
        var broken = new MySqlConnectionStringBuilder(fixture.ConnectionString) { Database = "broken" };

        var error = await Assert.ThrowsAsync<MySqlException>(
            () => DatabaseMigrator.MigrateAsync(broken.ConnectionString));
        Assert.Contains("BASE TABLE", error.Message);
    }
}