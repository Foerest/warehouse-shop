using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Application.Warehouses;

public sealed record GetMyPurchasesQuery(string BuyerId);

public sealed record MyPurchaseDto(string WarehouseId, string WarehouseName, VehicleDto Vehicle);

public sealed class GetMyPurchasesHandler(IWarehouseRepository repository)
    : IQueryHandler<GetMyPurchasesQuery, IReadOnlyList<MyPurchaseDto>>
{
    private readonly IWarehouseRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    public async Task<IReadOnlyList<MyPurchaseDto>> HandleAsync(
        GetMyPurchasesQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(query.BuyerId))
        {
            throw new DomainValidationException("BuyerId is required.");
        }

        IReadOnlyList<BuyerPurchase> purchases = await _repository
            .GetPurchasesByBuyerAsync(query.BuyerId, cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. purchases
                .OrderByDescending(p => p.Vehicle.SoldAtUtc)
                .Select(p => new MyPurchaseDto(p.WarehouseId, p.WarehouseName, WarehouseMapper.ToVehicleDto(p.Vehicle))),
        ];
    }
}
