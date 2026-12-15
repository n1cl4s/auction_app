using Microsoft.AspNetCore.Diagnostics;

namespace SimpleAuctions.Middleware;

// Returns 400 instead of 500 when the request body cannot be read, for example
// text or an out-of-range number where a number is expected.
public sealed class BadRequestExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException)
        {
            return false;
        }

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(
            new { message = "The request body is invalid." },
            cancellationToken);

        return true;
    }
}
