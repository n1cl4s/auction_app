using MySqlConnector;
using SimpleAuctions.Models;

namespace SimpleAuctions.Repositories;

public class AuctionRepository(IConfiguration configuration)
{
    private readonly string connectionString = configuration.GetConnectionString("AuctionDatabase")
        ?? throw new InvalidOperationException("Missing ConnectionStrings:AuctionDatabase.");

    // Lists auctions, with the option to filter by text, transmission, fuel, max price (highest bid or starting_price if no current bid) or status (active/closed)
    public async Task<List<Auction>> GetAll(
        string? search = null,
        string? transmission = null,
        string? fuelType = null,
        decimal? maxPrice = null,
        bool? active = null,
        string? sort = null,
        string? order = null,
        string? status = null)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();

        List<string> conditions = [];
        if (!string.IsNullOrWhiteSpace(search))
        {
            conditions.Add("(name LIKE @search OR car_model LIKE @search)");
            command.Parameters.AddWithValue("@search", $"%{search.Trim()}%");
        }
        if (!string.IsNullOrWhiteSpace(transmission))
        {
            conditions.Add("transmission = @transmission");
            command.Parameters.AddWithValue("@transmission", transmission.Trim());
        }
        if (!string.IsNullOrWhiteSpace(fuelType))
        {
            conditions.Add("fuel_type = @fuelType");
            command.Parameters.AddWithValue("@fuelType", fuelType.Trim());
        }
        if (maxPrice is not null)
        {
            conditions.Add("""
                COALESCE((SELECT MAX(amount) FROM bids WHERE bids.auction_id = auctions.id), starting_price) <= @maxPrice
                """);
            command.Parameters.AddWithValue("@maxPrice", maxPrice.Value);
        }
        if (active is not null)
        {
            conditions.Add(active.Value ? "start_time <= @now AND end_time > @now" : "end_time <= @now");
            command.Parameters.AddWithValue("@now", DateTime.UtcNow);
        }
        
        if (status is not null)
        {
            conditions.Add(StatusCondition(status));
            command.Parameters.AddWithValue("@statusNow", DateTime.UtcNow);
        }

        

        string where = conditions.Count > 0 ? "WHERE " + string.Join(" AND ", conditions) : "";
        // Sort auctions
        string orderBy = SortColumn(sort);
        string direction = SortDirection(order);

        command.CommandText = $"""
            SELECT id, name, end_time, seller_id, car_model, model_year, mileage_km,
                   transmission, fuel_type, description, color, starting_price, buy_now_price, start_time
            FROM auctions {where} ORDER BY {orderBy} {direction}, id;
            """;

        await using var reader = await command.ExecuteReaderAsync();
        List<Auction> auctions = [];
        while (await reader.ReadAsync())
            auctions.Add(ReadAuction(reader));
        return auctions;
    }

    // Lists all auctions that a specific seller has
    public async Task<List<Auction>> GetBySeller(int sellerId)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            """
            SELECT id, name, end_time, seller_id, car_model, model_year, mileage_km,
                   transmission, fuel_type, description, color, starting_price, buy_now_price, start_time
            FROM auctions WHERE seller_id = @sellerId ORDER BY end_time;
            """, connection);
        command.Parameters.AddWithValue("@sellerId", sellerId);
        await using var reader = await command.ExecuteReaderAsync();
        List<Auction> auctions = [];
        while (await reader.ReadAsync())
            auctions.Add(ReadAuction(reader));
        return auctions;
    }

    
    public async Task<List<Auction>> GetByBidder(int bidderId)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(
            """
            SELECT id, name, end_time, seller_id, car_model, model_year, mileage_km,
                   transmission, fuel_type, description, color, starting_price, buy_now_price, start_time
            FROM auctions
            WHERE id IN (SELECT auction_id FROM bids WHERE buyer_id = @bidderId)
            ORDER BY end_time;
            """, connection);
        command.Parameters.AddWithValue("@bidderId", bidderId);
        await using var reader = await command.ExecuteReaderAsync();
        List<Auction> auctions = [];
        while (await reader.ReadAsync())
            auctions.Add(ReadAuction(reader));
        return auctions;
    }

    public async Task<Auction?> GetById(int id, CancellationToken cancellationToken = default)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT id, name, end_time, seller_id, car_model, model_year, mileage_km,
                   transmission, fuel_type, description, color, starting_price, buy_now_price, start_time
            FROM auctions WHERE id = @id;
            """, connection);
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadAuction(reader) : null;
    }

    public async Task<Auction> Create(
        string name,
        DateTimeOffset endTime,
        int sellerId,
        string? carModel,
        int? modelYear,
        uint? mileageKm,
        string? transmission,
        string? fuelType,
        string? description,
        string? color,
        decimal? startingPrice,
        decimal? buyNowPrice,
        DateTimeOffset? startTime = null)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand("""
            INSERT INTO auctions (
                name, end_time, seller_id, car_model, model_year, mileage_km,
                transmission, fuel_type, description, color, starting_price, buy_now_price, start_time
            ) VALUES (
                @name, @end, @seller, @carModel, @modelYear, @mileageKm,
                @transmission, @fuelType, @description, @color, @startingPrice, @buyNowPrice, @start
            );
            """, connection);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@end", endTime.UtcDateTime);
        command.Parameters.AddWithValue("@seller", sellerId);
        command.Parameters.AddWithValue("@carModel", (object?)carModel ?? DBNull.Value);
        command.Parameters.AddWithValue("@modelYear", (object?)modelYear ?? DBNull.Value);
        command.Parameters.AddWithValue("@mileageKm", (object?)mileageKm ?? DBNull.Value);
        command.Parameters.AddWithValue("@transmission", (object?)transmission ?? DBNull.Value);
        command.Parameters.AddWithValue("@fuelType", (object?)fuelType ?? DBNull.Value);
        command.Parameters.AddWithValue("@description", (object?)description ?? DBNull.Value);
        command.Parameters.AddWithValue("@color", (object?)color ?? DBNull.Value);
        command.Parameters.AddWithValue("@startingPrice", (object?)startingPrice ?? DBNull.Value);
        command.Parameters.AddWithValue("@buyNowPrice", (object?)buyNowPrice ?? DBNull.Value);
        command.Parameters.AddWithValue("@start", (startTime ?? DateTimeOffset.UtcNow).UtcDateTime);
        await command.ExecuteNonQueryAsync();
        return new Auction(
            checked((int)command.LastInsertedId), name, endTime.ToUniversalTime(), sellerId,
            carModel, modelYear, mileageKm, transmission, fuelType, description, color, startingPrice, buyNowPrice);
    }

        // SQL condition for a status, an unknown status filters nothing
    private static string StatusCondition(string status) => status.Trim().ToLowerInvariant() switch
    {
        "upcoming" => "start_time > @statusNow",
        "active" => "start_time <= @statusNow AND end_time > @statusNow",
        "closed" => "end_time <= @statusNow",
        _ => "1 = 1"
    };


        // Column to sort by, id if the sort is unknown
    private static string SortColumn(string? sort) => sort?.Trim().ToLowerInvariant() switch
    {
        "endtime" => "end_time",
        "price" => "COALESCE((SELECT MAX(amount) FROM bids WHERE bids.auction_id = auctions.id), starting_price)",
        "name" => "name",
        "year" => "model_year",
        "mileage" => "mileage_km",
        _ => "id"
    };

    // DESC only when order is "desc", otherwise ASC
    private static string SortDirection(string? order) =>
        string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase) ? "DESC" : "ASC";

    private static Auction ReadAuction(MySqlDataReader reader) => new(
        reader.GetInt32("id"), reader.GetString("name"),
        new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("end_time"), DateTimeKind.Utc)),
        reader.GetInt32("seller_id"),
        ReadNullableString(reader, "car_model"),
        ReadNullableInt32(reader, "model_year"),
        ReadNullableUInt32(reader, "mileage_km"),
        ReadNullableString(reader, "transmission"),
        ReadNullableString(reader, "fuel_type"),
        ReadNullableString(reader, "description"),
        ReadNullableString(reader, "color"),
        ReadNullableDecimal(reader, "starting_price"),
        ReadNullableDecimal(reader, "buy_now_price"),
        new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime("start_time"), DateTimeKind.Utc)));

    private static string? ReadNullableString(MySqlDataReader reader, string column) =>
        reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetString(column);

    private static int? ReadNullableInt32(MySqlDataReader reader, string column) =>
        reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetInt32(column);

    private static uint? ReadNullableUInt32(MySqlDataReader reader, string column) =>
        reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetUInt32(column);

    private static decimal? ReadNullableDecimal(MySqlDataReader reader, string column) =>
        reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetDecimal(column);
}
