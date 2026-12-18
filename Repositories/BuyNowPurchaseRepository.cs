using MySqlConnector;
using SimpleAuctions.Models;

namespace SimpleAuctions.Repositories;

public sealed class BuyNowPurchaseRepository(IConfiguration configuration)
{
    private readonly string connectionString = configuration.GetConnectionString("AuctionDatabase")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:AuctionDatabase.");

    public async Task<BuyNowPurchase?> GetByAuction(int auctionId, CancellationToken cancellationToken = default)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new MySqlCommand("""
            SELECT auction_id, buyer_id, price, purchased_at
            FROM buy_now_purchases
            WHERE auction_id = @auctionId;
            """, connection);
        command.Parameters.AddWithValue("@auctionId", auctionId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new BuyNowPurchase(
                reader.GetInt32("auction_id"),
                reader.GetInt32("buyer_id"),
                reader.GetDecimal("price"),
                new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("purchased_at"), DateTimeKind.Utc)))
            : null;
    }

    public async Task<BuyNowPurchaseResult> TryCreate(
        int auctionId, int buyerId, CancellationToken cancellationToken = default)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var auction = await LockAuction(auctionId, connection, transaction, cancellationToken);
        if (auction is null)
            return new(null, BuyNowPurchaseFailure.AuctionNotFound);
        if (auction.SellerId == buyerId)
            return new(null, BuyNowPurchaseFailure.OwnAuction);
        if (auction.BuyNowPrice is null)
            return new(null, BuyNowPurchaseFailure.MissingBuyNowPrice);

        var now = DateTimeOffset.UtcNow;
        if (auction.StartTime > now)
            return new(null, BuyNowPurchaseFailure.AuctionNotStarted);
        if (now >= auction.EndTime)
            return new(null, BuyNowPurchaseFailure.AuctionEnded);
        if (await HasBidAtOrAbovePrice(
            auctionId, auction.BuyNowPrice.Value, connection, transaction, cancellationToken))
            return new(null, BuyNowPurchaseFailure.BidAtOrAboveBuyNowPrice);
        if (await IsSold(auctionId, connection, transaction, cancellationToken))
            return new(null, BuyNowPurchaseFailure.AlreadySold);

        var purchase = new BuyNowPurchase(auctionId, buyerId, auction.BuyNowPrice.Value, now);
        await using var command = new MySqlCommand("""
            INSERT INTO buy_now_purchases (auction_id, buyer_id, price, purchased_at)
            VALUES (@auctionId, @buyerId, @price, @purchasedAt);
            """, connection, transaction);
        command.Parameters.AddWithValue("@auctionId", auctionId);
        command.Parameters.AddWithValue("@buyerId", buyerId);
        command.Parameters.AddWithValue("@price", purchase.Price);
        command.Parameters.AddWithValue("@purchasedAt", purchase.PurchasedAt.UtcDateTime);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(purchase, null);
    }

    private sealed record AuctionForPurchase(
        DateTimeOffset EndTime, DateTimeOffset StartTime, int SellerId, decimal? BuyNowPrice);

    private static async Task<AuctionForPurchase?> LockAuction(
        int auctionId, MySqlConnection connection, MySqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand("""
            SELECT end_time, start_time, seller_id, buy_now_price
            FROM auctions
            WHERE id = @auctionId
            FOR UPDATE;
            """, connection, transaction);
        command.Parameters.AddWithValue("@auctionId", auctionId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            return null;

        return new AuctionForPurchase(
            new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("end_time"), DateTimeKind.Utc)),
            new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("start_time"), DateTimeKind.Utc)),
            reader.GetInt32("seller_id"),
            reader.IsDBNull(reader.GetOrdinal("buy_now_price"))
                ? null
                : reader.GetDecimal("buy_now_price"));
    }

    private static async Task<bool> HasBidAtOrAbovePrice(
        int auctionId, decimal price, MySqlConnection connection, MySqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand("""
            SELECT EXISTS(
                SELECT 1 FROM bids
                WHERE auction_id = @auctionId AND amount >= @price
            );
            """, connection, transaction);
        command.Parameters.AddWithValue("@auctionId", auctionId);
        command.Parameters.AddWithValue("@price", price);
        return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken));
    }

    private static async Task<bool> IsSold(
        int auctionId, MySqlConnection connection, MySqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new MySqlCommand(
            "SELECT EXISTS(SELECT 1 FROM buy_now_purchases WHERE auction_id = @auctionId);",
            connection, transaction);
        command.Parameters.AddWithValue("@auctionId", auctionId);
        return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken));
    }
}
