using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Endpoints;

public record BlockUserRequest(string? Reason);

public static class AdminEndpoints
{
    public static void MapAdminEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/users");

        // List all registered users
        group.MapGet("", async (
            HttpContext context,
            IUserRepository repository) =>
        {
            int? adminId = AuthenticationSession.GetUserId(context);

            // Verify authentication
            if (adminId is null)
                return Results.Unauthorized();

            var admin = await repository.GetById(adminId.Value);

            if (admin is null || admin.IsBlocked)
                return Results.Unauthorized();

            // Verify administrator privileges
            if (!admin.IsAdmin)
                return Results.StatusCode(403);

            var users = await repository.GetAllUsersAsync();

            return Results.Ok(users);
        });

        // Block a user
        group.MapPatch("/{id:int}/block", async (
            int id,
            BlockUserRequest data,
            HttpContext context,
            IUserRepository repository) =>
        {
            int? adminId = AuthenticationSession.GetUserId(context);

            // Verify authentication
            if (adminId is null)
                return Results.Unauthorized();

            var admin = await repository.GetById(adminId.Value);

            if (admin is null || admin.IsBlocked)
                return Results.Unauthorized();

            // Verify administrator privileges
            if (!admin.IsAdmin)
                return Results.StatusCode(403);

            // Validate the blocking reason
            if (string.IsNullOrWhiteSpace(data.Reason)
                || data.Reason.Length > 500)
            {
                return Results.BadRequest(new
                {
                    message = "A valid blocking reason is required."
                });
            }

            var user = await repository.GetById(id);

            if (user is null)
            {
                return Results.NotFound(new
                {
                    message = "User not found."
                });
            }

            // Prevent administrators from blocking themselves
            // or other administrators.
            if (user.Id == admin.Id || user.IsAdmin)
                return Results.StatusCode(403);

            if (user.IsBlocked)
            {
                return Results.Conflict(new
                {
                    message = "User is already blocked."
                });
            }

            // Block the user
            var blocked = await repository.BlockUserAsync(
                user.Id,
                admin.Id,
                data.Reason.Trim());

            if (!blocked)
            {
                return Results.Conflict(new
                {
                    message = "Unable to block user."
                });
            }

            return Results.NoContent();
        });

        // Unblock a user
        group.MapPatch("/{id:int}/unblock", async (
            int id,
            HttpContext context,
            IUserRepository repository) =>
        {
            int? adminId = AuthenticationSession.GetUserId(context);

            // Verify authentication
            if (adminId is null)
                return Results.Unauthorized();

            var admin = await repository.GetById(adminId.Value);

            if (admin is null || admin.IsBlocked)
                return Results.Unauthorized();

            // Verify administrator privileges
            if (!admin.IsAdmin)
                return Results.StatusCode(403);

            // Find the target user
            var user = await repository.GetById(id);

            if (user is null)
            {
                return Results.NotFound(new
                {
                    message = "User not found."
                });
            }

            // Verify that the user is blocked
            if (!user.IsBlocked)
            {
                return Results.Conflict(new
                {
                    message = "User is not blocked."
                });
            }

            // Remove the administrator block
            var unblocked = await repository.UnblockUserAsync(
                user.Id,
                admin.Id);

            if (!unblocked)
            {
                return Results.Conflict(new
                {
                    message = "Unable to unblock user."
                });
            }

            return Results.NoContent();
        });
    }
}
