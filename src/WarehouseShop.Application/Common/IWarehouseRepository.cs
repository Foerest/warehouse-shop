using WarehouseShop.Domain.Entities;

namespace WarehouseShop.Application.Common;

public interface IWarehouseRepository
{
    Task<ContinuationPage<Warehouse>> GetPageAsync(
        int pageSize,
        string? continuationToken,
        CancellationToken cancellationToken = default);

    Task<Warehouse?> GetByIdAsync(
        string id,
        CancellationToken cancellationToken = default);

    Task<Warehouse> ReplaceAsync(
        Warehouse warehouse,
        string expectedETag,
        CancellationToken cancellationToken = default);

    Task UpsertAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default);

    Task<bool> IsEmptyAsync(CancellationToken cancellationToken = default);

    /// <summary>All vehicles bought by <paramref name="buyerId"/>, across warehouses.</summary>
    Task<IReadOnlyList<BuyerPurchase>> GetPurchasesByBuyerAsync(
        string buyerId,
        CancellationToken cancellationToken = default);
}

public sealed record BuyerPurchase(string WarehouseId, string WarehouseName, Vehicle Vehicle);
