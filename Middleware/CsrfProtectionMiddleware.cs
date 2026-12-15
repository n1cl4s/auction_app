using Microsoft.AspNetCore.Antiforgery;

namespace SimpleAuctions.Middleware;

public sealed class CsrfProtectionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IAntiforgery antiforgery)
    {
        var method = context.Request.Method;

        // Safe HTTP methods do not require CSRF validation.
        if (HttpMethods.IsGet(method)
            || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method)
            || HttpMethods.IsTrace(method))
        {
            await next(context);
            return;
        }

        // Require a CSRF token in the request header.
        if (!context.Request.Headers.TryGetValue(
                "X-CSRF-TOKEN", out var token)
            || token.Count != 1
            || string.IsNullOrWhiteSpace(token.ToString()))
        {
            await RejectRequestAsync(context);
            return;
        }

        // Validate the antiforgery cookie and request token.
        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            await RejectRequestAsync(context);
            return;
        }

        await next(context);
    }

    private static async Task RejectRequestAsync(
        HttpContext context)
    {
        context.Response.StatusCode =
            StatusCodes.Status400BadRequest;

        await context.Response.WriteAsJsonAsync(new
        {
            message = "Missing or invalid CSRF token."
        });
    }
}
