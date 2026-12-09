using Microsoft.AspNetCore.Http;
using SimpleAuctions.Middleware;

namespace SimpleAuctions.Tests;

public sealed class BadRequestExceptionHandlerTests
{
    [Fact]
    public async Task OtherExceptionsAreNotHandled()
    {
        var handler = new BadRequestExceptionHandler();
        var context = new DefaultHttpContext();
        context.Response.StatusCode = StatusCodes.Status418ImATeapot;
        using var body = new MemoryStream();
        context.Response.Body = body;

        var handled = await handler.TryHandleAsync(
            context, new InvalidOperationException(), CancellationToken.None);

        Assert.False(handled);
        Assert.Equal(StatusCodes.Status418ImATeapot, context.Response.StatusCode);
        Assert.Equal(0, body.Length);
    }
}
