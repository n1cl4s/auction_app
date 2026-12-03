using MySqlConnector;
using SimpleAuctions.DTOs;
using SimpleAuctions.Models;

namespace SimpleAuctions.Repositories;

public class UserRepository(IConfiguration configuration) : IUserRepository
{
    private readonly string connectionString = configuration.GetConnectionString("AuctionDatabase")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:AuctionDatabase.");

    private const string UserColumns = """
        id, email, password_hash, is_admin,
        failed_login_attempts, lockout_end,
        is_blocked, blocked_at, blocked_by, block_reason,
        session_version
        """;

    public async Task<User?> GetByEmail(string email)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            $"SELECT {UserColumns} FROM users WHERE email = @email;",
            connection);

        command.Parameters.AddWithValue("@email", email);

        await using var reader = await command.ExecuteReaderAsync();

        return await reader.ReadAsync()
            ? ReadUser(reader)
            : null;
    }

    public async Task<User?> GetById(int id)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            $"SELECT {UserColumns} FROM users WHERE id = @id;",
            connection);

        command.Parameters.AddWithValue("@id", id);

        await using var reader = await command.ExecuteReaderAsync();

        return await reader.ReadAsync()
            ? ReadUser(reader)
            : null;
    }

    public async Task<User> Create(string email, string passwordHash)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            "INSERT INTO users (email, password_hash) VALUES (@email, @password);",
            connection);

        command.Parameters.AddWithValue("@email", email);
        command.Parameters.AddWithValue("@password", passwordHash);

        await command.ExecuteNonQueryAsync();

        return new User(
            checked((int)command.LastInsertedId),
            email,
            passwordHash
        );
    }

    // Updates the administrator status of an existing user.
    public async Task<bool> SetAdminAsync(int id, bool isAdmin)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            "UPDATE users SET is_admin = @isAdmin WHERE id = @id;",
            connection);

        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@isAdmin", isAdmin);

        return await command.ExecuteNonQueryAsync() > 0;
    }

    // Records a failed login attempt and locks the account
    // for 15 minutes after five failed attempts.
    // Records the lockout event within the same transaction.
    public async Task IncrementFailedLoginAttemptsAsync(int id)
    {
        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var transaction =
            await connection.BeginTransactionAsync();

        // MySQL evaluates single-table UPDATE assignments from left to right.
        await using var command = new MySqlCommand(
            """
            UPDATE users
            SET failed_login_attempts =
                CASE
                    WHEN lockout_end IS NOT NULL
                         AND lockout_end <= UTC_TIMESTAMP(6)
                    THEN 1
                    ELSE failed_login_attempts + 1
                END,
                lockout_end =
                CASE
                    WHEN failed_login_attempts >= 5
                    THEN DATE_ADD(UTC_TIMESTAMP(6), INTERVAL 15 MINUTE)
                    ELSE NULL
                END
            WHERE id = @id
                AND is_blocked = FALSE
                AND (
                    lockout_end IS NULL
                    OR lockout_end <= UTC_TIMESTAMP(6)
                );
            """,
            connection,
            transaction);

        command.Parameters.AddWithValue("@id", id);

        var affectedRows = await command.ExecuteNonQueryAsync();

        // Record the event only when this update triggers a lockout.
        if (affectedRows > 0)
        {
            await using var auditCommand = new MySqlCommand(
                """
                INSERT INTO audit_logs (
                    event_type,
                    target_user_id,
                    details,
                    created_at
                )
                SELECT
                    'ACCOUNT_LOCKED',
                    id,
                    'Account locked for 15 minutes after five failed login attempts.',
                    UTC_TIMESTAMP(6)
                FROM users
                WHERE id = @id
                    AND failed_login_attempts >= 5
                    AND lockout_end > UTC_TIMESTAMP(6);
                """,
                connection,
                transaction);

            auditCommand.Parameters.AddWithValue("@id", id);

            await auditCommand.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    // Resets failed login attempts after a successful login,
    // provided the account is not blocked or currently locked.
    public async Task<bool> ResetFailedLoginAttemptsAsync(int id)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            UPDATE users
            SET failed_login_attempts = 0,
                lockout_end = NULL
            WHERE id = @id
                AND is_blocked = FALSE
                AND (
                    lockout_end IS NULL
                    OR lockout_end <= UTC_TIMESTAMP(6)
                );
            """,
            connection);

        command.Parameters.AddWithValue("@id", id);

        return await command.ExecuteNonQueryAsync() > 0;
    }

    // Blocks a regular user, invalidates existing sessions and
    // records the administrator action within the same transaction.
    public async Task<bool> BlockUserAsync(
        int userId, int adminId, string reason)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var transaction =
            await connection.BeginTransactionAsync();

        await using var command = new MySqlCommand(
            """
            UPDATE users AS u
            JOIN users AS actor ON actor.id = @adminId
            SET u.is_blocked = TRUE,
                u.blocked_at = UTC_TIMESTAMP(6),
                u.blocked_by = @adminId,
                u.block_reason = @reason,
                u.session_version = u.session_version + 1
            WHERE u.id = @userId
                AND u.id <> @adminId
                AND u.is_admin = FALSE
                AND u.is_blocked = FALSE
                AND actor.is_admin = TRUE
                AND actor.is_blocked = FALSE;
            """,
            connection,
            transaction);

        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@adminId", adminId);
        command.Parameters.AddWithValue("@reason", reason);

        var affectedRows = await command.ExecuteNonQueryAsync();

        if (affectedRows == 0)
        {
            await transaction.RollbackAsync();
            return false;
        }

        // Record only successful administrator blocks.
        await using var auditCommand = new MySqlCommand(
            """
            INSERT INTO audit_logs (
                event_type,
                actor_user_id,
                target_user_id,
                details,
                created_at
            )
            VALUES (
                'USER_BLOCKED',
                @adminId,
                @userId,
                @reason,
                UTC_TIMESTAMP(6)
            );
            """,
            connection,
            transaction);

        auditCommand.Parameters.AddWithValue("@adminId", adminId);
        auditCommand.Parameters.AddWithValue("@userId", userId);
        auditCommand.Parameters.AddWithValue("@reason", reason);

        await auditCommand.ExecuteNonQueryAsync();

        await transaction.CommitAsync();

        return true;
    }

    // Removes an administrator block from a user account.
    // Temporary account lockout and session version remain unaffected.
    // Records the unblocking event within the same transaction.
    public async Task<bool> UnblockUserAsync(int userId, int adminId)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var transaction =
            await connection.BeginTransactionAsync();

        await using var command = new MySqlCommand(
            """
            UPDATE users AS u
            JOIN users AS actor ON actor.id = @adminId
            SET u.is_blocked = FALSE,
                u.blocked_at = NULL,
                u.blocked_by = NULL,
                u.block_reason = NULL
            WHERE u.id = @userId
                AND u.is_blocked = TRUE
                AND actor.is_admin = TRUE
                AND actor.is_blocked = FALSE;
            """,
            connection,
            transaction);

        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@adminId", adminId);

        var affectedRows = await command.ExecuteNonQueryAsync();

        if (affectedRows == 0)
        {
            await transaction.RollbackAsync();
            return false;
        }

        // Record only successful administrator unblocks.
        await using var auditCommand = new MySqlCommand(
            """
            INSERT INTO audit_logs (
                event_type,
                actor_user_id,
                target_user_id,
                details,
                created_at
            )
            VALUES (
                'USER_UNBLOCKED',
                @adminId,
                @userId,
                'Account unblocked by administrator.',
                UTC_TIMESTAMP(6)
            );
            """,
            connection,
            transaction);

        auditCommand.Parameters.AddWithValue("@adminId", adminId);
        auditCommand.Parameters.AddWithValue("@userId", userId);

        await auditCommand.ExecuteNonQueryAsync();

        await transaction.CommitAsync();

        return true;
    }

    // Returns registered users without exposing sensitive password information.
    public async Task<List<AdminUserResponseDto>> GetAllUsersAsync()
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            SELECT id, email, is_admin, is_blocked,
                   blocked_at, blocked_by, block_reason
            FROM users
            ORDER BY id;
            """,
            connection);

        await using var reader = await command.ExecuteReaderAsync();

        var users = new List<AdminUserResponseDto>();

        while (await reader.ReadAsync())
        {
            users.Add(new AdminUserResponseDto(
                reader.GetInt32("id"),
                reader.GetString("email"),
                reader.GetBoolean(reader.GetOrdinal("is_admin")),
                reader.GetBoolean(reader.GetOrdinal("is_blocked")),
                reader.IsDBNull(reader.GetOrdinal("blocked_at"))
                    ? null
                    : DateTime.SpecifyKind(
                        reader.GetDateTime("blocked_at"),
                        DateTimeKind.Utc),
                reader.IsDBNull(reader.GetOrdinal("blocked_by"))
                    ? null
                    : reader.GetInt32("blocked_by"),
                reader.IsDBNull(reader.GetOrdinal("block_reason"))
                    ? null
                    : reader.GetString("block_reason")
            ));
        }

        return users;
    }

    // Maps database values to the user model.
    private static User ReadUser(MySqlDataReader reader)
    {
        return new User(
            reader.GetInt32("id"),
            reader.GetString("email"),
            reader.GetString("password_hash"),
            reader.GetBoolean(reader.GetOrdinal("is_admin")),
            reader.GetInt32("failed_login_attempts"),
            reader.IsDBNull(reader.GetOrdinal("lockout_end"))
                ? null
                : DateTime.SpecifyKind(
                    reader.GetDateTime("lockout_end"),
                    DateTimeKind.Utc),
            reader.GetBoolean(reader.GetOrdinal("is_blocked")),
            reader.IsDBNull(reader.GetOrdinal("blocked_at"))
                ? null
                : DateTime.SpecifyKind(
                    reader.GetDateTime("blocked_at"),
                    DateTimeKind.Utc),
            reader.IsDBNull(reader.GetOrdinal("blocked_by"))
                ? null
                : reader.GetInt32("blocked_by"),
            reader.IsDBNull(reader.GetOrdinal("block_reason"))
                ? null
                : reader.GetString("block_reason"),
            reader.GetInt32("session_version")
        );
    }
}
