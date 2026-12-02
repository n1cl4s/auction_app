
namespace SimpleAuctions.Models;

public record User(
    int Id,
    string Email,
    string PasswordHash,
    bool IsAdmin = false,
    int FailedLoginAttempts = 0,
    DateTime? LockoutEnd = null,
    bool IsBlocked = false,
    DateTime? BlockedAt = null,
    int? BlockedBy = null,
    string? BlockReason = null,
    int SessionVersion = 0
);
