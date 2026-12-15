namespace SimpleAuctions.DTOs;

public record AdminUserResponseDto(
    int Id,
    string Email,
    bool IsAdmin,
    bool IsBlocked,
    DateTime? BlockedAt,
    int? BlockedBy,
    string? BlockReason
);
