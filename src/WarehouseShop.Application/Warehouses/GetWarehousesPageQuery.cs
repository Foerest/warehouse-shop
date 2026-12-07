using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Application.Warehouses;

public sealed record GetWarehousesPageQuery(int PageSize = 10, string? ContinuationToken = null);

public sealed class GetWarehousesPageHandler(IWarehouseRepository repository)
    : IQueryHandler<GetWarehousesPageQuery, ContinuationPage<WarehouseSummaryDto>>
{
    private readonly IWarehouseRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    public async Task<ContinuationPage<WarehouseSummaryDto>> HandleAsync(
        GetWarehousesPageQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.PageSize is < 1 or > 100)
        {
            throw new DomainValidationException("PageSize must be between 1 and 100.");
        }

        ContinuationPage<Warehouse> page = await _repository
            .GetPageAsync(query.PageSize, query.ContinuationToken, cancellationToken)
            .ConfigureAwait(false);

        var summaries = new List<WarehouseSummaryDto>(page.Items.Count);
        foreach (Warehouse warehouse in page.Items)
        {
            summaries.Add(WarehouseMapper.ToSummary(warehouse));
        }

        return new ContinuationPage<WarehouseSummaryDto>(summaries, page.ContinuationToken, page.HasMore);
    }
}
