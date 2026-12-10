using MySqlConnector;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Endpoints;

public static class BuyNowEndpoints
{
    public static void MapBuyNowEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auctions/{id:int}/buy-now", async (int id, HttpContext context,
            AuctionRepository auctions, BuyNowPurchaseRepository purchases, BidRepository bids) =>
        {
            int? buyerId = AuthenticationSession.GetUserId(context);
            if (buyerId is null) return Results.Unauthorized();
            var auction = await auctions.GetById(id);
            if (auction is null) return Results.NotFound();
            if (auction.SellerId == buyerId)
                return Results.Json(new { message = "You cannot buy your own auction." }, statusCode: 403);
            if (auction.BuyNowPrice is null)
                return Results.BadRequest(new { message = "Auction has no buy now price." });
            if (auction.StartTime > DateTimeOffset.UtcNow)
                return Results.BadRequest(new { message = "Auction has not started." });
            if (DateTimeOffset.UtcNow >= auction.EndTime)
                return Results.BadRequest(new { message = "Auction has ended." });
            var highest = (await bids.GetByAuction(id)).FirstOrDefault();
            if (highest is not null && highest.Amount >= auction.BuyNowPrice)
                return Results.BadRequest(new { message = "Bids are already at or above the buy now price." });
            if (await purchases.GetByAuction(id) is not null)
                return Results.Json(new { message = "Auction is already sold." }, statusCode: 409);
            try
            {
                var purchase = await purchases.Create(id, buyerId.Value, auction.BuyNowPrice.Value);
                return Results.Created($"/api/auctions/{id}/buy-now", purchase);
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Results.Json(new { message = "Auction is already sold." }, statusCode: 409);
            }
        });
    }
}
