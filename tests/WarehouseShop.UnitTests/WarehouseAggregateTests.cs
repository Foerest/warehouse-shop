using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Events;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.UnitTests;

public sealed class WarehouseAggregateTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BuyVehicles_marks_vehicles_sold_and_enqueues_domain_events()
    {
        Warehouse warehouse = CreateSampleWarehouse();

        IReadOnlyList<Vehicle> bought = warehouse.BuyVehicles([1, 2], "user-a", Now);

        Assert.Equal(2, bought.Count);
        Assert.True(warehouse.Vehicles[0].IsSold);
        Assert.True(warehouse.Vehicles[1].IsSold);
        Assert.Equal(Now, warehouse.Vehicles[0].SoldAtUtc);
        Assert.Equal("user-a", warehouse.Vehicles[0].BuyerId);

        IReadOnlyList<IDomainEvent> events = warehouse.DequeueDomainEvents();
        Assert.Equal(2, events.Count);
        VehiclePurchasedDomainEvent first = Assert.IsType<VehiclePurchasedDomainEvent>(events[0]);
        Assert.Equal("wh-1", first.WarehouseId);
        Assert.Equal(1, first.VehicleId);
        Assert.Equal("user-a", first.BuyerId);
        Assert.Empty(warehouse.DequeueDomainEvents());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BuyVehicles_requires_a_buyer(string buyerId)
    {
        Warehouse warehouse = CreateSampleWarehouse();

        Assert.Throws<DomainValidationException>(() => warehouse.BuyVehicles([1], buyerId, Now));
        Assert.False(warehouse.Vehicles[0].IsSold);
    }

    [Fact]
    public void BuyVehicles_rejects_unlicensed_vehicle_atomically_without_mutating_valid_vehicles()
    {
        Warehouse warehouse = CreateSampleWarehouse();

        Assert.Throws<VehicleNotLicensedException>(() => warehouse.BuyVehicles([1, 3], "user-a", Now));

        // Vehicle 1 must remain unsold because vehicle 3 failed validation.
        Assert.False(warehouse.Vehicles[0].IsSold);
        Assert.Empty(warehouse.DequeueDomainEvents());
    }

    [Fact]
    public void BuyVehicles_rejects_already_sold_and_missing_vehicles()
    {
        Warehouse warehouse = CreateSampleWarehouse();
        warehouse.BuyVehicles([1], "user-a", Now);
        warehouse.DequeueDomainEvents();

        Assert.Throws<VehicleAlreadySoldException>(() => warehouse.BuyVehicles([1], "user-a", Now));
        Assert.Throws<VehicleNotFoundException>(() => warehouse.BuyVehicles([999], "user-a", Now));
    }

    [Theory]
    [InlineData(-91, 0)]
    [InlineData(91, 0)]
    [InlineData(0, -181)]
    [InlineData(0, 181)]
    public void GeoLocation_rejects_out_of_range_coordinates(double lat, double lon)
    {
        Assert.Throws<DomainValidationException>(() => new GeoLocation(lat, lon));
    }

    private static Warehouse CreateSampleWarehouse() =>
        new(
            id: "wh-1",
            name: "Krakow-North",
            location: new GeoLocation(50.0647, 19.9450),
            vehicleSectionLocation: "Bay A",
            vehicles:
            [
                new Vehicle(1, "Toyota", "Corolla", 2024, 29000m, true, Now.AddDays(-10)),
                new Vehicle(2, "Mazda", "CX-5", 2023, 34000m, true, Now.AddDays(-10)),
                new Vehicle(3, "VW", "ID.4", 2025, 45000m, false, Now.AddDays(-5)),
            ]);
}
