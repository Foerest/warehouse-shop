using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;
using WarehouseShop.Infrastructure.Persistence;

namespace WarehouseShop.UnitTests;

public sealed class InMemoryWarehouseRepositoryTests
{
    [Fact]
    public async Task GetPageAsync_iterates_all_seeded_warehouses_with_continuation_tokens()
    {
        var repository = new InMemoryWarehouseRepository(SampleWarehouseSeed.CreateDefault());

        ContinuationPage<Warehouse> page1 = await repository.GetPageAsync(2, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.ContinuationToken);

        ContinuationPage<Warehouse> page2 = await repository.GetPageAsync(2, page1.ContinuationToken, TestContext.Current.CancellationToken);
        Assert.Equal(2, page2.Items.Count);
        Assert.True(page2.HasMore);
        Assert.NotNull(page2.ContinuationToken);

        ContinuationPage<Warehouse> page3 = await repository.GetPageAsync(2, page2.ContinuationToken, TestContext.Current.CancellationToken);
        Assert.Single(page3.Items);
        Assert.False(page3.HasMore);
        Assert.Null(page3.ContinuationToken);

        string[] allIds = [.. page1.Items.Concat(page2.Items).Concat(page3.Items).Select(w => w.Id)];
        Assert.Equal(5, allIds.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task ReplaceAsync_updates_etag_and_rejects_stale_etag()
    {
        var repository = new InMemoryWarehouseRepository(SampleWarehouseSeed.CreateDefault());
        Warehouse loaded = (await repository.GetByIdAsync("wh-krk-01", "Krakow-North", TestContext.Current.CancellationToken))!;

        loaded.BuyVehicles([101], new DateTimeOffset(2026, 3, 2, 12, 0, 0, TimeSpan.Zero));
        Warehouse updated = await repository.ReplaceAsync(loaded, loaded.ETag, TestContext.Current.CancellationToken);

        Assert.NotEqual(loaded.ETag, updated.ETag);

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() =>
            repository.ReplaceAsync(loaded, loaded.ETag, TestContext.Current.CancellationToken));
    }
}
