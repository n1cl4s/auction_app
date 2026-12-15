using SimpleAuctions.DTOs;
using SimpleAuctions.Repositories;
using SimpleAuctions.Security;

namespace SimpleAuctions.Endpoints;

public static class AuctionEndpoints
{
    public static void MapAuctionEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/auctions");
        // Lists auctions with option to filter and option to sort.
        group.MapGet("", async (
            string? search, string? transmission, string? fuelType,
            decimal? maxPrice, bool? active, string? sort, string? order, string? status,
            AuctionRepository repository) =>
                       {
                           if (!IsValidStatus(status))
                               return Results.BadRequest(new { message = "Status must be upcoming, active or closed." });
                           return Results.Ok(await repository.GetAll(search, transmission, fuelType, maxPrice, active, sort, order, status));
                       });


        // Lists the logged in user's auctions (as seller)
        group.MapGet("/mine", async (HttpContext context, AuctionRepository repository) =>
        {
            int? sellerId = AuthenticationSession.GetUserId(context);
            if (sellerId is null) return Results.Unauthorized();
            return Results.Ok(await repository.GetBySeller(sellerId.Value));
        });

        // Lists auctions the logged in user has bid on
        group.MapGet("/bidded", async (HttpContext context, AuctionRepository repository) =>
        {
            int? bidderId = AuthenticationSession.GetUserId(context);
            if (bidderId is null) return Results.Unauthorized();
            return Results.Ok(await repository.GetByBidder(bidderId.Value));
        });

        group.MapGet("/{id:int}", async (int id, AuctionRepository auctions, BidRepository bids, BuyNowPurchaseRepository purchases) =>
        {
            var auction = await auctions.GetById(id);
            if (auction is null) return Results.NotFound();
            var history = await bids.GetByAuction(id);
            var purchase = await purchases.GetByAuction(id);
            bool ended = purchase is not null || DateTimeOffset.UtcNow >= auction.EndTime;
            var highest = history.FirstOrDefault();
            return Results.Ok(new
            {
                auction.Id,
                auction.Name,
                auction.EndTime,
                auction.SellerId,
                auction.CarModel,
                auction.ModelYear,
                auction.MileageKm,
                auction.Transmission,
                auction.FuelType,
                auction.Description,
                auction.Color,
                auction.StartingPrice,
                auction.BuyNowPrice,
                ended,
                currentPrice = highest?.Amount,
                winnerId = purchase?.BuyerId ?? (ended ? highest?.BuyerId : null),
                bids = history
            });
        });
        group.MapPost("", async (CreateAuctionDto data, HttpContext context, AuctionRepository repository) =>
        {
            int? sellerId = AuthenticationSession.GetUserId(context);
            if (sellerId is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(data.Name) || data.Name.Trim().Length > 200
                || data.EndTime <= DateTimeOffset.UtcNow || data.EndTime.Year < 1000)
                return Results.BadRequest(new { message = "Name (1–200 characters) and a future endTime are required." });
            if (!IsValidCarDetails(data))
                return Results.BadRequest(new { message = "Car details or prices are invalid." });
            if (data.StartTime >= data.EndTime)
                return Results.BadRequest(new { message = "Start time must be before end time." });
            if (data.StartingPrice is null || data.StartingPrice < 1000 || decimal.Truncate(data.StartingPrice.Value) != data.StartingPrice)
                return Results.BadRequest(new { message = "Starting price must be at least 1000 kr and whole kronor." });
            if (data.BuyNowPrice <= data.StartingPrice)
                return Results.BadRequest(new { message = "Buy now price must be higher than the starting price." });
            if (data.BuyNowPrice % 1 > 0)
                return Results.BadRequest(new { message = "Buy now price must be in whole kronor." });
            var auction = await repository.Create(
                data.Name.Trim(), data.EndTime, sellerId.Value, data.CarModel, data.ModelYear,
                data.MileageKm, data.Transmission, data.FuelType, data.Description, data.Color,
                data.StartingPrice, data.BuyNowPrice, data.StartTime);
            return Results.Created($"/api/auctions/{auction.Id}", auction);
        });
    }

    // No status is fine (no filter), otherwise it must be one of the three
    private static bool IsValidStatus(string? status) =>
        string.IsNullOrWhiteSpace(status)
        || status.Trim().ToLowerInvariant() is "upcoming" or "active" or "closed";

    private static bool IsValidCarDetails(CreateAuctionDto data) =>
        FitsIn(data.CarModel, 200)
        && IsValidYear(data.ModelYear)
        && IsValidTransmission(data.Transmission)
        && IsValidFuelType(data.FuelType)
        && FitsIn(data.Color, 50)
        && IsValidPrice(data.StartingPrice)
        && IsValidPrice(data.BuyNowPrice);

    // Optional transmission values must match the supported options.
    private static bool IsValidTransmission(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || value.Trim().ToLowerInvariant() is "manual" or "automatic";

    // Optional fuel values must match the supported options.
    private static bool IsValidFuelType(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || value.Trim().ToLowerInvariant() is
            "petrol" or "diesel" or "electric" or "hybrid" or "lpg" or "other";

    // An empty text is fine, otherwise it must fit in the database column
    private static bool FitsIn(string? text, int maxLength) =>
        text is null || text.Length <= maxLength;

    private static bool IsValidYear(int? year) =>
        year is null or (>= 0 and <= ushort.MaxValue);

    private static bool IsValidPrice(decimal? price) =>
        price is null || (price >= 0 && price <= 9_999_999_999.99m && decimal.Round(price.Value, 2) == price.Value);
}
