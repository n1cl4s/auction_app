using MySqlConnector;
using SimpleAuctions.Models;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Endpoints;

public static class BuyNowEndpoints
{
    public static void MapBuyNowEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auctions/{id:int}/buy-now", async (int id, HttpContext context,
            BuyNowPurchaseRepository purchases, CancellationToken cancellationToken) =>
        {
            int? buyerId = AuthenticationSession.GetUserId(context);
            if (buyerId is null) return Results.Unauthorized();

            try
            {
                var result = await purchases.TryCreate(id, buyerId.Value, cancellationToken);
                if (result.Purchase is not null)
                    return Results.Created($"/api/auctions/{id}/buy-now", result.Purchase);

                return result.Failure switch
                {
                    BuyNowPurchaseFailure.AuctionNotFound => Results.NotFound(),
                    BuyNowPurchaseFailure.OwnAuction =>
                        Results.Json(new { message = "You cannot buy your own auction." }, statusCode: 403),
                    BuyNowPurchaseFailure.MissingBuyNowPrice =>
                        Results.BadRequest(new { message = "Auction has no buy now price." }),
                    BuyNowPurchaseFailure.AuctionNotStarted =>
                        Results.BadRequest(new { message = "Auction has not started." }),
                    BuyNowPurchaseFailure.AuctionEnded =>
                        Results.BadRequest(new { message = "Auction has ended." }),
                    BuyNowPurchaseFailure.BidAtOrAboveBuyNowPrice =>
                        Results.BadRequest(new { message = "Bids are already at or above the buy now price." }),
                    BuyNowPurchaseFailure.AlreadySold =>
                        Results.Json(new { message = "Auction is already sold." }, statusCode: 409),
                    _ => throw new InvalidOperationException("The buy now attempt returned no outcome.")
                };
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Results.Json(new { message = "Auction is already sold." }, statusCode: 409);
            }
        });
    }
}
