using MySqlConnector;

namespace SimpleAuctions.Database;

public static class DatabaseMigrator
{
    // Defines the security columns required by the user repository.
    private static readonly (string Name, string Definition)[] UserColumns =
    [
        ("is_admin", "BOOLEAN NOT NULL DEFAULT FALSE"),
        ("failed_login_attempts", "INT UNSIGNED NOT NULL DEFAULT 0"),
        ("lockout_end", "DATETIME(6) NULL COMMENT 'UTC'"),
        ("is_blocked", "BOOLEAN NOT NULL DEFAULT FALSE"),
        ("blocked_at", "DATETIME(6) NULL COMMENT 'UTC'"),
        ("blocked_by", "INT NULL"),
        ("block_reason", "VARCHAR(500) NULL"),
        ("session_version", "INT NOT NULL DEFAULT 0")
    ];

    // Defines the auction columns that were added after the first version.
    private static readonly (string Name, string Definition)[] AuctionColumns =
    [
        ("start_time", "DATETIME(6) NOT NULL DEFAULT (UTC_TIMESTAMP(6)) COMMENT 'UTC'")
    ];

    // Updates existing databases without removing stored data.
    public static async Task MigrateAsync(
        string connectionString, int lockSeconds = 30)
    {
        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        // Serialize migrations across application instances.
        await using var lockCommand = new MySqlCommand(
            """
            SELECT GET_LOCK(
                CONCAT('migrate:', SHA2(DATABASE(), 224)),
                @lockSeconds
            );
            """,
            connection);

        lockCommand.CommandTimeout = 35;
        lockCommand.Parameters.AddWithValue("@lockSeconds", lockSeconds);

        var lockResult = await lockCommand.ExecuteScalarAsync();

        if (Convert.ToString(lockResult) != "1")
        {
            throw new InvalidOperationException(
                "Could not acquire the database migration lock.");
        }

        try
        {
            foreach (var column in UserColumns)
            {
                await EnsureColumnExistsAsync(
                    connection,
                    "users",
                    column.Name,
                    column.Definition);
            }

            foreach (var column in AuctionColumns)
            {
                await EnsureColumnExistsAsync(
                    connection,
                    "auctions",
                    column.Name,
                    column.Definition);
            }

            await EnsureAuditLogsTableExistsAsync(connection);
        }
        finally
        {
            // Release the lock using the same database connection.
            await using var releaseCommand = new MySqlCommand(
                """
                SELECT RELEASE_LOCK(
                    CONCAT('migrate:', SHA2(DATABASE(), 224))
                );
                """,
                connection);

            await releaseCommand.ExecuteScalarAsync();
        }
    }

    // Adds a column only when the table exists and the column is missing.
    private static async Task EnsureColumnExistsAsync(
        MySqlConnection connection,
        string tableName,
        string columnName,
        string definition)
    {
        await using var tableCommand = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM information_schema.TABLES
            WHERE TABLE_SCHEMA = DATABASE()
                AND TABLE_NAME = @tableName;
            """,
            connection);

        tableCommand.Parameters.AddWithValue(
            "@tableName", tableName);

        var tableExists = Convert.ToInt32(
            await tableCommand.ExecuteScalarAsync()) > 0;

        if (!tableExists)
        {
            return;
        }

        await using var checkCommand = new MySqlCommand(
            """
            SELECT COUNT(*)
            FROM information_schema.COLUMNS
            WHERE TABLE_SCHEMA = DATABASE()
                AND TABLE_NAME = @tableName
                AND COLUMN_NAME = @columnName;
            """,
            connection);

        checkCommand.Parameters.AddWithValue(
            "@tableName", tableName);
        checkCommand.Parameters.AddWithValue(
            "@columnName", columnName);

        var exists = Convert.ToInt32(
            await checkCommand.ExecuteScalarAsync()) > 0;

        if (exists)
        {
            return;
        }

        await using var alterCommand = new MySqlCommand(
            $"ALTER TABLE `{tableName}` ADD COLUMN `{columnName}` {definition};",
            connection);

        await alterCommand.ExecuteNonQueryAsync();
    }

    // Creates the audit log table when it does not exist.
    private static async Task EnsureAuditLogsTableExistsAsync(
        MySqlConnection connection)
    {
        await using var command = new MySqlCommand(
            """
            CREATE TABLE IF NOT EXISTS audit_logs (
                id BIGINT AUTO_INCREMENT PRIMARY KEY,
                event_type VARCHAR(50) NOT NULL,
                actor_user_id INT NULL,
                target_user_id INT NULL,
                details VARCHAR(500) NULL,
                created_at DATETIME(6) NOT NULL
                    DEFAULT CURRENT_TIMESTAMP(6) COMMENT 'UTC',

                INDEX audit_event_type (event_type),
                INDEX audit_actor_user (actor_user_id),
                INDEX audit_created_at (created_at)
            ) ENGINE=InnoDB;
            """,
            connection);

        await command.ExecuteNonQueryAsync();
    }
}
