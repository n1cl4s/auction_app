using MySqlConnector;
using SimpleAuctions.Models;
using SimpleAuctions.Rules;

namespace SimpleAuctions.Repositories;

public class BidRepository(IConfiguration configuration)
{
    private readonly string connectionString = configuration.GetConnectionString("AuctionDatabase")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:AuctionDatabase.");

    public async Task<List<Bid>> GetByAuction(int auctionId)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand("""
            SELECT id, amount, time, buyer_id, auction_id FROM bids
            WHERE auction_id = @auction ORDER BY amount DESC, id;
            """, connection);
        command.Parameters.AddWithValue("@auction", auctionId);
        await using var reader = await command.ExecuteReaderAsync();
        List<Bid> bids = [];
        while (await reader.ReadAsync())
            bids.Add(new Bid(reader.GetInt32("id"), reader.GetDecimal("amount"),
                new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("time"), DateTimeKind.Utc)),
                reader.GetInt32("buyer_id"), reader.GetInt32("auction_id")));
        return bids;
    }

    public async Task<(Bid? Bid, string? Error, bool Found, bool Forbidden)> Create(int auctionId, decimal amount, int buyerId)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
                var auction = await LockAuction(auctionId, connection, transaction);
        if (auction is null)
            return (null, "Auction not found.", false, false);
        string? notOpen = NotOpenForBids(auction);
        if (notOpen is not null)
            return (null, notOpen, true, false);
        if (auction.SellerId == buyerId)
            return (null, "You cannot bid on your own auction.", true, true);
        if (await IsSold(auctionId, connection, transaction))
            return (null, "Auction is already sold.", true, false);
        decimal? highestBid = await GetHighestBid(auctionId, connection, transaction);
        var now = DateTimeOffset.UtcNow;
        string? error = BidRules.Validate(amount, auction.EndTime, now, auction.SellerId, buyerId,
            highestBid, auction.StartPrice!.Value);
        if (error is not null)
            return (null, error, true, false);

        var bid = await InsertBid(auctionId, amount, buyerId, now, connection, transaction);
        await transaction.CommitAsync();
        return (bid, null, true, false);
    } 
    private sealed record AuctionForBid(DateTimeOffset EndTime, DateTime StartTime, int SellerId, decimal? StartPrice);

    // Locks the auction until the transaction is done, so bids are checked one at a time
    private static async Task<AuctionForBid?> LockAuction(int auctionId, MySqlConnection connection, MySqlTransaction transaction)
    {
        await using var command = new MySqlCommand(
            "SELECT end_time, start_time, seller_id, starting_price FROM auctions WHERE id = @id FOR UPDATE;", connection, transaction);
        command.Parameters.AddWithValue("@id", auctionId);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;
        return new AuctionForBid(
            new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("end_time"), DateTimeKind.Utc)),
            reader.GetDateTime("start_time"),
            reader.GetInt32("seller_id"),
            reader.IsDBNull(reader.GetOrdinal("starting_price")) ? null : reader.GetDecimal("starting_price"));
    }
    // The reason why the auction takes no bids, null if it does
    private static string? NotOpenForBids(AuctionForBid auction)
    {
        if (auction.StartTime > DateTime.UtcNow)
            return "Auction has not started.";
        return auction.StartPrice is null ? "Auction has no starting price." : null;
    }

    private static async Task<Bid> InsertBid(int auctionId, decimal amount, int buyerId, DateTimeOffset now,
        MySqlConnection connection, MySqlTransaction transaction)
    {
        await using var insert = new MySqlCommand("""
            INSERT INTO bids (amount, time, buyer_id, auction_id)
            VALUES (@amount, @time, @buyer, @auction);
            """, connection, transaction);
        insert.Parameters.AddWithValue("@amount", amount);
        insert.Parameters.AddWithValue("@time", now.UtcDateTime);
        insert.Parameters.AddWithValue("@buyer", buyerId);
        insert.Parameters.AddWithValue("@auction", auctionId);
        await insert.ExecuteNonQueryAsync();
        return new Bid(checked((int)insert.LastInsertedId), amount, now, buyerId, auctionId);
    }
    // True if someone has bought the auction with buy now
    private static async Task<bool> IsSold(int auctionId, MySqlConnection connection, MySqlTransaction transaction)
    {
        await using var command = new MySqlCommand(
            "SELECT COUNT(*) FROM buy_now_purchases WHERE auction_id = @id;", connection, transaction);
        command.Parameters.AddWithValue("@id", auctionId);
        return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
    }

    // The highest bid, null if there are no bids
    private static async Task<decimal?> GetHighestBid(int auctionId, MySqlConnection connection, MySqlTransaction transaction)
    {
        await using var command = new MySqlCommand(
            "SELECT MAX(amount) FROM bids WHERE auction_id = @id;", connection, transaction);
        command.Parameters.AddWithValue("@id", auctionId);
        var highest = await command.ExecuteScalarAsync();
        return highest is DBNull ? null : (decimal)highest!;
    }
}
