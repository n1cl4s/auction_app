using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using SimpleAuctions.Database;
using SimpleAuctions.Endpoints;
using SimpleAuctions.Middleware;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<AuctionRepository>();
builder.Services.AddScoped<BidRepository>();
builder.Services.AddScoped<AuctionImageRepository>();
builder.Services.AddScoped<BuyNowPurchaseRepository>();
builder.Services.AddScoped<AuditLogRepository>();

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

// Store active authentication sessions in memory.
builder.Services.AddMemoryCache();

// Configure cookie-based authentication.
builder.Services
    .AddAuthentication(
        CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = AuthenticationSession.CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Strict;

        options.Cookie.SecurePolicy =
            builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;

        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;

        // Return API status codes instead of redirects.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode =
                StatusCodes.Status401Unauthorized;

            return Task.CompletedTask;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode =
                StatusCodes.Status403Forbidden;

            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

// Configure CSRF protection.
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "SimpleAuctions.Csrf";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Strict;

    options.Cookie.SecurePolicy =
        builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
});

// Configure rate limiting for login requests.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.AddPolicy("LoginPolicy", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                QueueProcessingOrder =
                    QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }));
});

builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

// Apply database migrations before accepting requests.
var connectionString =
    app.Configuration.GetConnectionString("AuctionDatabase")
    ?? throw new InvalidOperationException(
        "Missing ConnectionStrings:AuctionDatabase.");

await DatabaseMigrator.MigrateAsync(connectionString);

app.UseExceptionHandler();
app.UseRouting();
app.UseRateLimiter();

// Authenticate and validate incoming sessions.
app.UseAuthentication();
app.UseMiddleware<SessionSecurityMiddleware>();
app.UseAuthorization();

// Validate CSRF tokens before processing unsafe requests.
app.UseMiddleware<CsrfProtectionMiddleware>();

app.MapGet("/", () => Results.Ok(new
{
    message = "Simple Auctions API"
}));

// Issues a CSRF token for subsequent requests.
app.MapGet("/api/auth/csrf", (
    HttpContext context,
    IAntiforgery antiforgery) =>
{
    var tokens = antiforgery.GetAndStoreTokens(context);

    context.Response.Headers.CacheControl = "no-store";

    return Results.Ok(new
    {
        token = tokens.RequestToken
    });
});

app.MapGet("/health", () => Results.Ok()).AllowAnonymous();

app.MapUserEndpoints();
app.MapAuthEndpoints();
app.MapAuctionEndpoints();
app.MapBidEndpoints();
app.MapAuctionImageEndpoints();
app.MapBuyNowEndpoints();
app.MapAdminEndpoints();
app.MapFrontendEndpoints();
app.Run();

public partial class Program { }
