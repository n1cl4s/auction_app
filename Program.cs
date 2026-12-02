using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using SimpleAuctions.Database;
using SimpleAuctions.Endpoints;
using SimpleAuctions.Middleware;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<AuctionRepository>();
builder.Services.AddScoped<BidRepository>();
builder.Services.AddScoped<AuctionImageRepository>();
builder.Services.AddScoped<BuyNowPurchaseRepository>();
builder.Services.AddScoped<AuditLogRepository>();

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services.AddDistributedMemoryCache();

builder.Services.AddSession(options =>
{
    options.Cookie.Name = "SimpleAuctions.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    options.IdleTimeout = TimeSpan.FromMinutes(30);
});

// Configure rate limiting for login requests.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("LoginPolicy", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString()
                ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true
            }));
});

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
app.UseSession();
app.UseMiddleware<SessionSecurityMiddleware>();

app.MapGet("/", () => Results.Ok(new { message = "Simple Auctions API" }));

app.MapUserEndpoints();
app.MapAuthEndpoints();
app.MapAuctionEndpoints();
app.MapBidEndpoints();
app.MapAuctionImageEndpoints();
app.MapAdminEndpoints();

app.Run();

public partial class Program { }