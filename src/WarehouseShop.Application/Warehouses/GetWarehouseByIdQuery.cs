using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Application.Warehouses;

public sealed record GetWarehouseByIdQuery(string WarehouseId);

public sealed class GetWarehouseByIdHandler(IWarehouseRepository repository)
    : IQueryHandler<GetWarehouseByIdQuery, WarehouseDetailDto>
{
    private readonly IWarehouseRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    public async Task<WarehouseDetailDto> HandleAsync(
        GetWarehouseByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query.WarehouseId))
        {
            throw new DomainValidationException("WarehouseId is required.");
        }

        Warehouse? warehouse = await _repository
            .GetByIdAsync(query.WarehouseId.Trim(), cancellationToken)
            .ConfigureAwait(false);

        if (warehouse is null)
        {
            throw new WarehouseNotFoundException(
                $"Warehouse '{query.WarehouseId}' was not found.");
        }

        return WarehouseMapper.ToDetail(warehouse);
    }
}
