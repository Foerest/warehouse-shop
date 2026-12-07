using System.Net;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;
using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;
using WarehouseShop.Infrastructure.Options;

namespace WarehouseShop.Infrastructure.Persistence;

public sealed class CosmosWarehouseRepository(
    CosmosClient cosmosClient,
    IOptions<CosmosDbOptions> options)
    : IWarehouseRepository
{
    /// <summary>
    /// Each warehouse is its own logical partition. A warehouse is one small aggregate that is always read
    /// and written by id, so point reads and replaces need nothing but the id, and clients never have to know
    /// a storage detail (the 2021 code partitioned on <c>/name</c> but read with the id, so lookups missed).
    /// </summary>
    public const string PartitionKeyPath = "/id";

    private readonly Container _container =
        (cosmosClient ?? throw new ArgumentNullException(nameof(cosmosClient)))
        .GetContainer(
            (options ?? throw new ArgumentNullException(nameof(options))).Value.DatabaseName,
            options.Value.ContainerName);

    public async Task<ContinuationPage<Warehouse>> GetPageAsync(
        int pageSize,
        string? continuationToken,
        CancellationToken cancellationToken = default)
    {
        // No ORDER BY: with one partition per warehouse it would be a cross-partition sort on every page
        // (extra RU), and continuation tokens already give a stable order across pages.
        var queryDefinition = new QueryDefinition("SELECT * FROM c");
        var requestOptions = new QueryRequestOptions { MaxItemCount = pageSize };

        using FeedIterator<WarehouseDocument> iterator = _container.GetItemQueryIterator<WarehouseDocument>(
            queryDefinition,
            continuationToken: string.IsNullOrWhiteSpace(continuationToken) ? null : continuationToken,
            requestOptions: requestOptions);

        if (!iterator.HasMoreResults)
        {
            return new ContinuationPage<Warehouse>([], null, false);
        }

        FeedResponse<WarehouseDocument> response;
        try
        {
            response = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.BadRequest && continuationToken is not null)
        {
            throw new DomainValidationException("Invalid continuationToken.", ex);
        }

        var warehouses = new List<Warehouse>(response.Count);
        foreach (WarehouseDocument doc in response)
        {
            warehouses.Add(doc.ToDomain());
        }

        string? nextToken = response.ContinuationToken;
        bool hasMore = !string.IsNullOrEmpty(nextToken);
        return new ContinuationPage<Warehouse>(warehouses, hasMore ? nextToken : null, hasMore);
    }

    public async Task<Warehouse?> GetByIdAsync(
        string id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            ItemResponse<WarehouseDocument> response = await _container
                .ReadItemAsync<WarehouseDocument>(id, new PartitionKey(id), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Resource.ToDomain();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Warehouse> ReplaceAsync(
        Warehouse warehouse,
        string expectedETag,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        WarehouseDocument document = WarehouseDocument.FromDomain(warehouse);
        var requestOptions = new ItemRequestOptions { IfMatchEtag = expectedETag };

        try
        {
            ItemResponse<WarehouseDocument> response = await _container
                .ReplaceItemAsync(
                    document,
                    document.Id,
                    new PartitionKey(document.Id),
                    requestOptions,
                    cancellationToken)
                .ConfigureAwait(false);
            return response.Resource.ToDomain();
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new ConcurrencyConflictException(
                $"Warehouse '{warehouse.Id}' was modified concurrently (stale ETag).",
                ex);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new WarehouseNotFoundException($"Warehouse '{warehouse.Id}' was not found.", ex);
        }
    }

    public async Task UpsertAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        WarehouseDocument document = WarehouseDocument.FromDomain(warehouse);
        await _container
            .UpsertItemAsync(document, new PartitionKey(document.Id), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BuyerPurchase>> GetPurchasesByBuyerAsync(
        string buyerId,
        CancellationToken cancellationToken = default)
    {
        // Cross-partition by nature: one buyer's purchases span warehouses. Fine at this size; at scale, project
        // purchases into a container partitioned by buyerId (e.g. from the change feed) instead.
        QueryDefinition query = new QueryDefinition(
                "SELECT c.id AS warehouseId, c.name AS warehouseName, v AS vehicle " +
                "FROM c JOIN v IN c.vehicles WHERE v.buyerId = @buyerId")
            .WithParameter("@buyerId", buyerId);

        var purchases = new List<BuyerPurchase>();
        using FeedIterator<BuyerPurchaseDocument> iterator = _container.GetItemQueryIterator<BuyerPurchaseDocument>(query);
        while (iterator.HasMoreResults)
        {
            foreach (BuyerPurchaseDocument row in await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false))
            {
                purchases.Add(new BuyerPurchase(row.WarehouseId, row.WarehouseName, row.Vehicle.ToDomain()));
            }
        }

        return purchases;
    }

    public async Task<bool> IsEmptyAsync(CancellationToken cancellationToken = default)
    {
        using FeedIterator<string> iterator = _container.GetItemQueryIterator<string>(
            new QueryDefinition("SELECT VALUE c.id FROM c"),
            requestOptions: new QueryRequestOptions { MaxItemCount = 1 });

        while (iterator.HasMoreResults)
        {
            FeedResponse<string> page = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);
            if (page.Count > 0)
            {
                return false;
            }
        }

        return true;
    }
}
