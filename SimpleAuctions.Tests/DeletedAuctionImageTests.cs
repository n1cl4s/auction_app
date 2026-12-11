using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;

namespace SimpleAuctions.Tests;

[Collection(AuctionApiCollection.Name)]
public sealed class DeletedAuctionImageTests(AuctionApiFixture fixture)
{
    // The auction is deleted while an image is being uploaded
    [Fact]
    public async Task AuctionDeletedDuringUploadTest()
    {
        await fixture.ResetDatabaseAsync();
        using var client = fixture.CreateClient();
        await TestData.RegisterAndLoginAsync(client, TestData.UniqueEmail());
        using var create = await client.PostAsJsonAsync("/api/auctions", new
        {
            name = "Image test car",
            endTime = DateTimeOffset.UtcNow.AddDays(1),
            startingPrice = 1000m
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var auction = await create.Content.ReadFromJsonAsync<JsonElement>();
        var id = auction.GetProperty("id").GetInt32();

        // Upload an image, and delete the auction in the middle of it
        var deleted = 0;
        using var content = new SlowImage(async () =>
        {
            await using var connection = new MySqlConnection(fixture.ConnectionString);
            await connection.OpenAsync();
            await using var delete = new MySqlCommand("DELETE FROM auctions WHERE id = @id;", connection);
            delete.Parameters.AddWithValue("@id", id);
            deleted = await delete.ExecuteNonQueryAsync();
        });
        using var response = await client.PostAsync($"/api/auctions/{id}/images", content);

        Assert.Equal(1, deleted);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // An image that is so big that the API must start reading it before we can send all of it
    private sealed class SlowImage : HttpContent
    {
        private readonly Func<Task> beforeEnd;

        public SlowImage(Func<Task> beforeEnd)
        {
            this.beforeEnd = beforeEnd;
            Headers.ContentType = new MediaTypeHeaderValue("image/png");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var image = new byte[500_000];
            byte[] pngStart = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
            pngStart.CopyTo(image, 0);
            await stream.WriteAsync(image);
            await beforeEnd();
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
