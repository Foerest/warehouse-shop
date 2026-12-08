using Microsoft.Extensions.Time.Testing;
using WarehouseShop.Application.Common;
using WarehouseShop.Application.Warehouses;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Events;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.UnitTests;

public sealed class BuyWarehouseVehiclesHandlerTests
{
    [Fact]
    public async Task HandleAsync_does_not_dispatch_domain_events_when_persistence_throws_ConcurrencyConflict()
    {
        var now = new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);
        var warehouse = new Warehouse(
            id: "wh-1",
            name: "Krakow-North",
            location: new GeoLocation(50.06, 19.94),
            vehicleSectionLocation: "Bay A",
            vehicles: [new Vehicle(101, "Toyota", "Corolla", 2024, 29500m, true, now.AddDays(-1))],
            eTag: "\"etag-1\"");

        var repository = new ConflictingReplaceRepository(warehouse);
        var dispatcher = new RecordingDispatcher();
        var handler = new BuyWarehouseVehiclesHandler(repository, dispatcher, new FakeTimeProvider(now));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            handler.HandleAsync(
                new BuyWarehouseVehiclesCommand("wh-1", "user-a", "\"etag-stale\"", [101]),
                TestContext.Current.CancellationToken));

        Assert.Empty(dispatcher.DispatchedEvents);
    }

    [Fact]
    public async Task HandleAsync_dispatches_domain_events_after_successful_replace()
    {
        var now = new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);
        var warehouse = new Warehouse(
            id: "wh-1",
            name: "Krakow-North",
            location: new GeoLocation(50.06, 19.94),
            vehicleSectionLocation: "Bay A",
            vehicles: [new Vehicle(101, "Toyota", "Corolla", 2024, 29500m, true, now.AddDays(-1))],
            eTag: "\"etag-1\"");

        var repository = new SucceedingReplaceRepository(warehouse);
        var dispatcher = new RecordingDispatcher();
        var handler = new BuyWarehouseVehiclesHandler(repository, dispatcher, new FakeTimeProvider(now));

        PurchaseReceiptDto receipt = await handler.HandleAsync(
            new BuyWarehouseVehiclesCommand("wh-1", "user-a", "\"etag-1\"", [101]),
            TestContext.Current.CancellationToken);

        Assert.Equal("\"etag-2\"", receipt.NewETag);
        Assert.Equal(29500m, receipt.TotalPrice);
        Assert.Single(dispatcher.DispatchedEvents);
    }

    private sealed class RecordingDispatcher : IDomainEventDispatcher
    {
        public List<IDomainEvent> DispatchedEvents { get; } = [];

        public Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            DispatchedEvents.AddRange(domainEvents);
            return Task.CompletedTask;
        }
    }

    private sealed class ConflictingReplaceRepository(Warehouse warehouse) : IWarehouseRepository
    {
        public Task<ContinuationPage<Warehouse>> GetPageAsync(int pageSize, string? continuationToken, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Warehouse?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
            => Task.FromResult<Warehouse?>(warehouse);

        public Task<Warehouse> ReplaceAsync(Warehouse updated, string expectedETag, CancellationToken cancellationToken = default)
            => throw new ConcurrencyConflictException("ETag mismatch");

        public Task UpsertAsync(Warehouse updated, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<bool> IsEmptyAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<IReadOnlyList<BuyerPurchase>> GetPurchasesByBuyerAsync(string buyerId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class SucceedingReplaceRepository(Warehouse warehouse) : IWarehouseRepository
    {
        public Task<ContinuationPage<Warehouse>> GetPageAsync(int pageSize, string? continuationToken, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<Warehouse?> GetByIdAsync(string id, CancellationToken cancellationToken = default)
            => Task.FromResult<Warehouse?>(warehouse);

        public Task<Warehouse> ReplaceAsync(Warehouse updated, string expectedETag, CancellationToken cancellationToken = default)
        {
            var persisted = new Warehouse(
                updated.Id,
                updated.Name,
                updated.Location,
                updated.VehicleSectionLocation,
                updated.Vehicles,
                "\"etag-2\"");
            return Task.FromResult(persisted);
        }

        public Task UpsertAsync(Warehouse updated, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<bool> IsEmptyAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<IReadOnlyList<BuyerPurchase>> GetPurchasesByBuyerAsync(string buyerId, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
