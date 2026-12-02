
namespace SimpleAuctions.Models;

public record AuditLog(
    long Id,
    string EventType,
    int? ActorUserId,
    int? TargetUserId,
    string? Details,
    DateTime CreatedAt
);
