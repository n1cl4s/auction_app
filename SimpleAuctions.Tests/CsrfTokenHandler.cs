using System.Text.Json;

namespace SimpleAuctions.Tests;

internal sealed class CsrfTokenHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        // Safe HTTP methods do not require a CSRF token.
        var method = request.Method.Method;

        if (method is "GET" or "HEAD" or "OPTIONS" or "TRACE")
        {
            return await base.SendAsync(
                request, cancellationToken);
        }

        // Preserve explicitly supplied tokens.
        if (request.Headers.Contains("X-CSRF-TOKEN"))
        {
            return await base.SendAsync(
                request, cancellationToken);
        }

        // Obtain a token for the current authentication state.
        using var tokenRequest = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(request.RequestUri!, "/api/auth/csrf"));

        using var tokenResponse = await base.SendAsync(
            tokenRequest, cancellationToken);

        tokenResponse.EnsureSuccessStatusCode();

        using var json = JsonDocument.Parse(
            await tokenResponse.Content.ReadAsStringAsync(
                cancellationToken));

        var token = json.RootElement
            .GetProperty("token")
            .GetString()
            ?? throw new InvalidOperationException(
                "The API did not return a CSRF token.");

        request.Headers.Add("X-CSRF-TOKEN", token);

        return await base.SendAsync(
            request, cancellationToken);
    }
}
