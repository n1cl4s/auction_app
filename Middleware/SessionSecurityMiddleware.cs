
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Middleware;

public sealed class SessionSecurityMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        UserRepository repository)
    {
        int? userId = context.Session.GetInt32("UserId");

        if (userId.HasValue)
        {
            // Verify that the authenticated user still has access.
            var user = await repository.GetById(userId.Value);

            if (user is null || user.IsBlocked)
            {
                // Clear the session and remove the session cookie.
                context.Session.Clear();
                context.Response.Cookies.Delete("SimpleAuctions.Session");

                context.Response.StatusCode =
                    StatusCodes.Status401Unauthorized;

                return;
            }
        }

        // Continue processing the request.
        await next(context);
    }
}
