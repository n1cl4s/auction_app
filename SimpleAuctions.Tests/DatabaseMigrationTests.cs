using SimpleAuctions.Database;
using MySqlConnector;
using Testcontainers.MySql;

namespace SimpleAuctions.Tests;

public class DatabaseMigrationTests
{
    [Fact]
    public async Task ExistingDatabase_ShouldBeMigrated()
    {
        // Arrange: Create an isolated legacy database.
        await using var database = new MySqlBuilder("mysql:8.4")
            .WithDatabase("simple_car_auctions")
            .WithUsername("root")
            .WithPassword("test-password")
            .Build();

        await database.StartAsync();

        var connectionString = database.GetConnectionString();

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var legacySchema = new MySqlCommand(
            """
            CREATE TABLE users (
                id INT AUTO_INCREMENT PRIMARY KEY,
                email VARCHAR(254) NOT NULL UNIQUE,
                password_hash VARCHAR(512) NOT NULL
            ) ENGINE=InnoDB;

            INSERT INTO users (email, password_hash)
            VALUES ('existing@example.com', 'existing-hash');
            """,
            connection);

        await legacySchema.ExecuteNonQueryAsync();

        // Act: Start the application twice to verify
        // that the migration can safely be repeated.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var factory =
                new AuctionApiFactory(connectionString);

            using var client = factory.CreateClient();

            using var response = await client.GetAsync("/");
            response.EnsureSuccessStatusCode();
        }

        // Assert: All required security columns exist.
        await using var columnsCommand = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
                AND TABLE_NAME = 'users'
                AND COLUMN_NAME IN (
                    'is_admin',
                    'failed_login_attempts',
                    'lockout_end',
                    'is_blocked',
                    'blocked_at',
                    'blocked_by',
                    'block_reason',
                    'session_version'
                );
            """,
            connection);

        var columnCount = Convert.ToInt32(
            await columnsCommand.ExecuteScalarAsync());

        Assert.Equal(8, columnCount);

        // Verify that existing user data is preserved.
        await using var userCommand = new MySqlCommand(
            """
            SELECT COUNT(*) FROM users
            WHERE email = 'existing@example.com'
                AND password_hash = 'existing-hash'
                AND is_admin = FALSE
                AND is_blocked = FALSE
                AND failed_login_attempts = 0
                AND session_version = 0;
            """,
            connection);

        var userCount = Convert.ToInt32(
            await userCommand.ExecuteScalarAsync());

        Assert.Equal(1, userCount);

        // Verify that the audit log table exists.
        await using var auditCommand = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM information_schema.TABLES
            WHERE TABLE_SCHEMA = DATABASE()
                AND TABLE_NAME = 'audit_logs';
            """,
            connection);

        var auditTableCount = Convert.ToInt32(
            await auditCommand.ExecuteScalarAsync());

        Assert.Equal(1, auditTableCount);
    }

    [Fact]
    public async Task ExistingAuctionsTable_ShouldGetStartTime()
    {
        // Arrange: Create an old auctions table without start_time.
        await using var database = new MySqlBuilder("mysql:8.4")
            .WithDatabase("simple_car_auctions")
            .WithUsername("root")
            .WithPassword("test-password")
            .Build();

        await database.StartAsync();

        var connectionString = database.GetConnectionString();

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var legacySchema = new MySqlCommand(
            """
            CREATE TABLE users (
                id INT AUTO_INCREMENT PRIMARY KEY,
                email VARCHAR(254) NOT NULL UNIQUE,
                password_hash VARCHAR(512) NOT NULL
            ) ENGINE=InnoDB;

            CREATE TABLE auctions (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(200) NOT NULL,
                end_time DATETIME(6) NOT NULL
            ) ENGINE=InnoDB;

            INSERT INTO auctions (name, end_time)
            VALUES ('Old auction', UTC_TIMESTAMP(6) + INTERVAL 1 DAY);
            """,
            connection);

        await legacySchema.ExecuteNonQueryAsync();

        // Act: Start the application twice.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var factory =
                new AuctionApiFactory(connectionString);

            using var client = factory.CreateClient();

            using var response = await client.GetAsync("/");
            response.EnsureSuccessStatusCode();
        }

        // Assert: The column exists and the old auction got a start time.
        await using var auctionCommand = new MySqlCommand(
            """
            SELECT COUNT(*) FROM auctions
            WHERE name = 'Old auction'
                AND start_time IS NOT NULL
                AND start_time <= UTC_TIMESTAMP(6);
            """,
            connection);

        var auctionCount = Convert.ToInt32(
            await auctionCommand.ExecuteScalarAsync());

        Assert.Equal(1, auctionCount);
    }

    [Fact]
    public async Task ConcurrentMigrations_ShouldCompleteWithoutErrors()
    {
        // Arrange
        await using var database = new MySqlBuilder("mysql:8.4")
            .WithDatabase("simple_car_auctions")
            .WithUsername("root")
            .WithPassword("test-password")
            .Build();

        await database.StartAsync();

        var connectionString = database.GetConnectionString();

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var legacySchema = new MySqlCommand(
            """
            CREATE TABLE users (
                id INT AUTO_INCREMENT PRIMARY KEY,
                email VARCHAR(254) NOT NULL UNIQUE,
                password_hash VARCHAR(512) NOT NULL
            ) ENGINE=InnoDB;

            CREATE TABLE auctions (
                id INT AUTO_INCREMENT PRIMARY KEY,
                name VARCHAR(200) NOT NULL,
                end_time DATETIME(6) NOT NULL
            ) ENGINE=InnoDB;
            """,
            connection);

        await legacySchema.ExecuteNonQueryAsync();

        // Act
        var migrations = Enumerable.Range(0, 8)
            .Select(_ => DatabaseMigrator.MigrateAsync(connectionString))
            .ToArray();

        await Task.WhenAll(migrations);

        // Assert
        await using var command = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
                AND TABLE_NAME = 'users'
                AND COLUMN_NAME IN (
                    'is_admin',
                    'failed_login_attempts',
                    'lockout_end',
                    'is_blocked',
                    'blocked_at',
                    'blocked_by',
                    'block_reason',
                    'session_version'
                );
            """,
            connection);

        var columnCount = Convert.ToInt32(
            await command.ExecuteScalarAsync());

        Assert.Equal(8, columnCount);
    }

    [Fact]
    public async Task Migration_ShouldWaitForExistingLock()
    {
        // Arrange
        await using var database = new MySqlBuilder("mysql:8.4")
            .WithDatabase("simple_car_auctions")
            .WithUsername("root")
            .WithPassword("test-password")
            .Build();

        await database.StartAsync();

        var connectionString = database.GetConnectionString();

        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var lockCommand = new MySqlCommand(
            """
            SELECT GET_LOCK(
                CONCAT('migrate:', SHA2(DATABASE(), 224)),
                0
            );
            """,
            connection);

        Assert.Equal(1, Convert.ToInt32(
            await lockCommand.ExecuteScalarAsync()));

        // Act
        var migration = DatabaseMigrator.MigrateAsync(
            connectionString);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));

            // Assert: Migration must wait while the lock is held.
            Assert.False(migration.IsCompleted);
        }
        finally
        {
            await using var releaseCommand = new MySqlCommand(
                """
                SELECT RELEASE_LOCK(
                    CONCAT('migrate:', SHA2(DATABASE(), 224))
                );
                """,
                connection);

            await releaseCommand.ExecuteScalarAsync();

            await migration.WaitAsync(TimeSpan.FromSeconds(15));
        }

        Assert.True(migration.IsCompletedSuccessfully);
    }
}
