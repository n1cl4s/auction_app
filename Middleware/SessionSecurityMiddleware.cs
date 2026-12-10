using SimpleAuctions.Models;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Middleware;

public sealed class SessionSecurityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        UserRepository repository,
        AuditLogRepository auditLogRepository)
    {
        int? userId = AuthenticationSession.GetUserId(context);

        int? sessionVersion =
            AuthenticationSession.GetSessionVersion(context);

        if (userId.HasValue)
        {
            // Verify that the authenticated user still has access.
            var user = await repository.GetById(userId.Value);

            // Verify that the authentication session is still active.
            var isActive = AuthenticationSession.IsActive(context);

                        // Reject deleted users, blocked users and revoked sessions.
            var reason = GetRejectionReason(user, sessionVersion, isActive);
            if (reason is not null)
            {

                // Revoke the session and remove the authentication cookie.
                await AuthenticationSession.SignOutAsync(context);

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
        else if (context.User.Identity?.IsAuthenticated == true)
        {
            // Reject authenticated identities without a valid user ID.
            await AuthenticationSession.SignOutAsync(context);

            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            return;
        }

        // Continue processing the request.
        await next(context);
    }

    
    // The reason why the session is no longer valid, null if it is valid
    private static string? GetRejectionReason(User? user, int? sessionVersion, bool isActive)
    {
        if (user is null)
            return "User no longer exists.";
        if (user.IsBlocked)
            return "Account blocked.";
        if (sessionVersion != user.SessionVersion)
            return "Session version mismatch.";
        return isActive ? null : "Authentication session is no longer active.";
    }
}