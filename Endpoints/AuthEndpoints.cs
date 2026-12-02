
using Microsoft.AspNetCore.Identity;
using SimpleAuctions.DTOs;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;

namespace SimpleAuctions.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auth/login");

        // Log in user
        group.MapPost("", async (
            LoginDto data,
            HttpContext context,
            UserRepository repository,
            AuditLogRepository auditLogRepository,
            IPasswordHasher<User> hasher) =>
        {
            if (string.IsNullOrWhiteSpace(data.Email)
                || string.IsNullOrEmpty(data.Password)
                || data.Email.Length > 254
                || data.Password.Length > 128)
            {
                return Results.BadRequest(new
                {
                    message = "Email and password are required."
                });
            }

            var user = await repository.GetByEmail(
                data.Email.Trim().ToLowerInvariant());

            // Reject unknown users
            if (user is null)
            {
                await auditLogRepository.CreateAsync(
                    "LOGIN_FAILED",
                    details: "Unknown user");

                return Results.Unauthorized();
            }

            // Reject users blocked by an administrator
            if (user.IsBlocked)
            {
                await auditLogRepository.CreateAsync(
                    "LOGIN_FAILED",
                    targetUserId: user.Id,
                    details: "Account blocked");

                return Results.Unauthorized();
            }

            // Reject temporarily locked accounts
            if (user.LockoutEnd.HasValue &&
                user.LockoutEnd.Value > DateTime.UtcNow)
            {
                await auditLogRepository.CreateAsync(
                    "LOGIN_FAILED",
                    targetUserId: user.Id,
                    details: "Account temporarily locked");

                return Results.Unauthorized();
            }

            // Verify password and record failed login attempts
            if (hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                data.Password) == PasswordVerificationResult.Failed)
            {
                await repository.IncrementFailedLoginAttemptsAsync(user.Id);

                await auditLogRepository.CreateAsync(
                    "LOGIN_FAILED",
                    targetUserId: user.Id,
                    details: "Invalid password");

                return Results.Unauthorized();
            }

            // Reset failed attempts after successful authentication
            if (!await repository.ResetFailedLoginAttemptsAsync(user.Id))
            {
                await auditLogRepository.CreateAsync(
                    "LOGIN_FAILED",
                    targetUserId: user.Id,
                    details: "Account access denied");

                return Results.Unauthorized();
            }

            // Record the successful authentication in the audit log
            await auditLogRepository.CreateAsync(
                "LOGIN_SUCCEEDED",
                actorUserId: user.Id);

            // Create authenticated session with the current session version
            context.Session.Clear();
            context.Session.SetInt32("UserId", user.Id);
            context.Session.SetInt32("SessionVersion", user.SessionVersion);

            return Results.Ok(new
            {
                user = new UserResponseDto(user.Id, user.Email)
            });
        })
        .RequireRateLimiting("LoginPolicy");

        // Get currently authenticated user
        group.MapGet("", async (
            HttpContext context,
            UserRepository repository) =>
        {
            int? id = context.Session.GetInt32("UserId");

            if (id is null)
                return Results.Unauthorized();

            var user = await repository.GetById(id.Value);

            // Reject deleted or blocked users
            if (user is null || user.IsBlocked)
            {
                context.Session.Clear();

                return Results.Unauthorized();
            }

            return Results.Ok(new
            {
                authenticated = true,
                user = new UserResponseDto(user.Id, user.Email)
            });
        });

        // Log out user, clear session and record the logout event
        group.MapDelete("", async (
            HttpContext context,
            AuditLogRepository auditLogRepository) =>
        {
            int? userId = context.Session.GetInt32("UserId");

            // Clear the session and remove the session cookie
            context.Session.Clear();
            context.Response.Cookies.Delete("SimpleAuctions.Session");

            // Record logout only for authenticated users
            if (userId.HasValue)
            {
                await auditLogRepository.CreateAsync(
                    "LOGOUT",
                    actorUserId: userId.Value);
            }

            return Results.NoContent();
        });

        // Check administrator access
        app.MapGet("/api/auth/admin", async (
            HttpContext context,
            UserRepository repository) =>
        {
            int? userId = context.Session.GetInt32("UserId");

            // Return 401 if the user is not logged in
            if (userId is null)
                return Results.Unauthorized();

            var user = await repository.GetById(userId.Value);

            // Reject deleted or blocked users
            if (user is null || user.IsBlocked)
            {
                context.Session.Clear();

                return Results.Unauthorized();
            }

            // Return 403 if the user is not an administrator
            if (!user.IsAdmin)
                return Results.StatusCode(403);

            // Grant access to administrators
            return Results.Ok(new
            {
                message = "Admin access granted."
            });
        });
    }
}
