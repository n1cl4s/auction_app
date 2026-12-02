
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Middleware;

public sealed class SessionSecurityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        UserRepository repository,
        AuditLogRepository auditLogRepository)
    {
        int? userId = context.Session.GetInt32("UserId");
        int? sessionVersion = context.Session.GetInt32("SessionVersion");

        if (userId.HasValue)
        {
            // Verify that the authenticated user still has access.
            var user = await repository.GetById(userId.Value);

            // Reject deleted users, blocked users and revoked sessions.
            if (user is null
                || user.IsBlocked
                || sessionVersion != user.SessionVersion)
            {
                // Determine why the session is no longer valid.
                var reason = user is null
                    ? "User no longer exists."
                    : user.IsBlocked
                        ? "Account blocked."
                        : "Session version mismatch.";

                // Clear the session and remove the session cookie.
                context.Session.Clear();
                context.Response.Cookies.Delete("SimpleAuctions.Session");

                // Record the rejected session in the audit log.
                await auditLogRepository.CreateAsync(
                    "SESSION_REVOKED",
                    targetUserId: userId.Value,
                    details: reason);

                context.Response.StatusCode =
                    StatusCodes.Status401Unauthorized;

                return;
            }
        }

        // Continue processing the request.
        await next(context);
    }
}
