using System.Globalization;
using System.Text;
using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Infrastructure.Persistence;

public sealed class InMemoryWarehouseRepository : IWarehouseRepository
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, WarehouseDocument> _documents = new(StringComparer.Ordinal);
    private long _etagSequence;

    public InMemoryWarehouseRepository(IEnumerable<Warehouse>? seedWarehouses = null)
    {
        if (seedWarehouses is not null)
        {
            foreach (Warehouse warehouse in seedWarehouses)
            {
                string key = ComposeKey(warehouse.Id, warehouse.Name);
                string nextETag = NextETag();
                _documents[key] = WarehouseDocument.FromDomain(warehouse, nextETag);
            }
        }
    }

    public Task<ContinuationPage<Warehouse>> GetPageAsync(
        int pageSize,
        string? continuationToken,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int offset = ParseOffset(continuationToken);

        List<WarehouseDocument> ordered;
        lock (_gate)
        {
            ordered = [.. _documents.Values.OrderBy(d => d.Id, StringComparer.Ordinal)];
        }

        if (offset >= ordered.Count)
        {
            return Task.FromResult(new ContinuationPage<Warehouse>([], null, false));
        }

        int take = Math.Min(pageSize, ordered.Count - offset);
        var pageItems = new List<Warehouse>(take);
        for (int i = 0; i < take; i++)
        {
            pageItems.Add(ordered[offset + i].ToDomain());
        }

        int nextOffset = offset + take;
        bool hasMore = nextOffset < ordered.Count;
        string? nextToken = hasMore ? EncodeOffset(nextOffset) : null;

        return Task.FromResult(new ContinuationPage<Warehouse>(pageItems, nextToken, hasMore));
    }

    public Task<Warehouse?> GetByIdAsync(
        string id,
        string partitionKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string key = ComposeKey(id, partitionKey);
        lock (_gate)
        {
            return Task.FromResult(_documents.TryGetValue(key, out WarehouseDocument? doc) ? doc.ToDomain() : null);
        }
    }

    public Task<Warehouse> ReplaceAsync(
        Warehouse warehouse,
        string expectedETag,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        cancellationToken.ThrowIfCancellationRequested();

        string key = ComposeKey(warehouse.Id, warehouse.Name);
        lock (_gate)
        {
            if (!_documents.TryGetValue(key, out WarehouseDocument? existing))
            {
                throw new WarehouseNotFoundException(
                    $"Warehouse '{warehouse.Id}' in partition '{warehouse.Name}' was not found.");
            }

            if (!string.Equals(existing.ETag, expectedETag, StringComparison.Ordinal))
            {
                throw new ConcurrencyConflictException(
                    $"Warehouse '{warehouse.Id}' was modified concurrently (expected ETag {expectedETag}, current {existing.ETag}).");
            }

            WarehouseDocument updated = WarehouseDocument.FromDomain(warehouse, NextETag());
            _documents[key] = updated;
            return Task.FromResult(updated.ToDomain());
        }
    }

    public Task UpsertAsync(
        Warehouse warehouse,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        cancellationToken.ThrowIfCancellationRequested();

        string key = ComposeKey(warehouse.Id, warehouse.Name);
        lock (_gate)
        {
            _documents[key] = WarehouseDocument.FromDomain(warehouse, NextETag());
        }

        return Task.CompletedTask;
    }

    private string NextETag()
        => string.Create(CultureInfo.InvariantCulture, $"\"etag-{Interlocked.Increment(ref _etagSequence)}\"");

    private static string ComposeKey(string id, string partitionKey) => $"{partitionKey}::{id}";

    private static string EncodeOffset(int offset)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(offset.ToString(CultureInfo.InvariantCulture)));

    private static int ParseOffset(string? continuationToken)
    {
        if (string.IsNullOrWhiteSpace(continuationToken))
        {
            return 0;
        }

        try
        {
            string raw = Encoding.UTF8.GetString(Convert.FromBase64String(continuationToken));
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out int offset) && offset >= 0)
            {
                return offset;
            }
        }
        catch (FormatException ex)
        {
            throw new DomainValidationException("Invalid continuationToken.", ex);
        }

        throw new DomainValidationException("Invalid continuationToken.");
    }
}
