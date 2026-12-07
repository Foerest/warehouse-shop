using System.Text.Json;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Infrastructure.Persistence;

namespace WarehouseShop.UnitTests;

public sealed class CosmosSystemTextJsonSerializerTests
{
    [Fact]
    public void Serializer_round_trips_WarehouseDocument_with_cosmos_id_and_partitionKey()
    {
        var serializer = new CosmosSystemTextJsonSerializer();
        var warehouse = new Warehouse(
            id: "wh-krk-01",
            name: "Krakow-North",
            location: new GeoLocation(50.0891, 19.9366),
            vehicleSectionLocation: "Bay A",
            vehicles: [new Vehicle(101, "Toyota", "Corolla", 2024, 29500m, true, new DateTimeOffset(2026, 2, 10, 9, 0, 0, TimeSpan.Zero))],
            eTag: "\"etag-99\"");

        WarehouseDocument doc = WarehouseDocument.FromDomain(warehouse);

        using Stream stream = serializer.ToStream(doc);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        copy.Position = 0;

        using JsonDocument rawJson = JsonDocument.Parse(copy.ToArray());
        Assert.Equal("wh-krk-01", rawJson.RootElement.GetProperty("id").GetString());
        Assert.Equal("Krakow-North", rawJson.RootElement.GetProperty("partitionKey").GetString());
        Assert.Equal("\"etag-99\"", rawJson.RootElement.GetProperty("_etag").GetString());

        copy.Position = 0;
        WarehouseDocument roundTripped = serializer.FromStream<WarehouseDocument>(copy);
        Assert.Equal("wh-krk-01", roundTripped.Id);
        Assert.Equal("Krakow-North", roundTripped.PartitionKey);
        Assert.Single(roundTripped.Vehicles);
    }
}
