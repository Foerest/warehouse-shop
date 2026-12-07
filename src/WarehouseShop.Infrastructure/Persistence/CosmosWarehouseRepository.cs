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
        var queryDefinition = new QueryDefinition("SELECT * FROM c ORDER BY c.id");
        var requestOptions = new QueryRequestOptions { MaxItemCount = pageSize };

        using FeedIterator<WarehouseDocument> iterator = _container.GetItemQueryIterator<WarehouseDocument>(
            queryDefinition,
            continuationToken: string.IsNullOrWhiteSpace(continuationToken) ? null : continuationToken,
            requestOptions: requestOptions);

        if (!iterator.HasMoreResults)
        {
            return new ContinuationPage<Warehouse>([], null, false);
        }

        FeedResponse<WarehouseDocument> response = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);
        var warehouses = new List<Warehouse>(response.Count);
        foreach (WarehouseDocument doc in response)
        {
            warehouses.Add(doc.ToDomain());
        }

        string? nextToken = response.ContinuationToken;
        bool hasMore = !string.IsNullOrEmpty(nextToken) && iterator.HasMoreResults;
        return new ContinuationPage<Warehouse>(warehouses, nextToken, hasMore);
    }

    public async Task<Warehouse?> GetByIdAsync(
        string id,
        string partitionKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            ItemResponse<WarehouseDocument> response = await _container
                .ReadItemAsync<WarehouseDocument>(id, new PartitionKey(partitionKey), cancellationToken: cancellationToken)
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
                    new PartitionKey(document.PartitionKey),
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
            throw new WarehouseNotFoundException(
                $"Warehouse '{warehouse.Id}' in partition '{warehouse.Name}' was not found.",
                ex);
        }
    }

    public async Task UpsertAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);

        WarehouseDocument document = WarehouseDocument.FromDomain(warehouse);
        await _container
            .UpsertItemAsync(document, new PartitionKey(document.PartitionKey), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }
}
