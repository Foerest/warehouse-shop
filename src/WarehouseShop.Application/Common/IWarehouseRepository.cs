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
        string partitionKey,
        CancellationToken cancellationToken = default);

    Task<Warehouse> ReplaceAsync(
        Warehouse warehouse,
        string expectedETag,
        CancellationToken cancellationToken = default);

    Task UpsertAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default);
}
