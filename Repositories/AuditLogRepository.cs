
using MySqlConnector;

namespace SimpleAuctions.Repositories;

public class AuditLogRepository(IConfiguration configuration)
{
    private readonly string connectionString =
        configuration.GetConnectionString("AuctionDatabase")
        ?? throw new InvalidOperationException(
            "Missing ConnectionStrings:AuctionDatabase.");

    // Records a security-related event in the audit log.
    public async Task CreateAsync(
        string eventType,
        int? actorUserId = null,
        int? targetUserId = null,
        string? details = null)
    {
        await using var connection =
            new MySqlConnection(connectionString);

        await connection.OpenAsync();

        await using var command = new MySqlCommand(
            """
            INSERT INTO audit_logs (
                event_type,
                actor_user_id,
                target_user_id,
                details,
                created_at
            )
            VALUES (
                @eventType,
                @actorUserId,
                @targetUserId,
                @details,
                UTC_TIMESTAMP(6)
            );
            """,
            connection);

        command.Parameters.AddWithValue(
            "@eventType", eventType);

        command.Parameters.AddWithValue(
            "@actorUserId", actorUserId);

        command.Parameters.AddWithValue(
            "@targetUserId", targetUserId);

        command.Parameters.AddWithValue(
            "@details", details);

        await command.ExecuteNonQueryAsync();
    }
}
