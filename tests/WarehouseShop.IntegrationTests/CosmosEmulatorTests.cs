using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WarehouseShop.Api.Endpoints;
using WarehouseShop.Application.Common;
using WarehouseShop.Application.Warehouses;
using WarehouseShop.Domain.Entities;
using WarehouseShop.Domain.Exceptions;
using WarehouseShop.Infrastructure.Options;
using WarehouseShop.Infrastructure.Persistence;

namespace WarehouseShop.IntegrationTests;

/// <summary>
/// Runs the real <see cref="CosmosWarehouseRepository"/> and the API's Cosmos wiring against the Azure Cosmos DB
/// emulator. Configure with <c>COSMOS_EMULATOR_ENDPOINT</c> (e.g. <c>http://localhost:8081</c>) and
/// <c>COSMOS_EMULATOR_KEY</c>. Without them the tests are skipped locally; CI sets <c>COSMOS_TESTS_REQUIRED=true</c>
/// so a missing emulator fails the build instead of silently skipping.
/// Every test uses its own database, deleted afterwards.
/// </summary>
public sealed class CosmosEmulatorTests : IAsyncLifetime
{
    private readonly string _databaseName = $"ws-test-{Guid.NewGuid():N}";
    private CosmosClient? _client;

    private static string? Endpoint => Environment.GetEnvironmentVariable("COSMOS_EMULATOR_ENDPOINT");

    private static string? Key => Environment.GetEnvironmentVariable("COSMOS_EMULATOR_KEY");

    private CosmosClient Client => _client ?? throw new InvalidOperationException("Client not initialised.");

    public ValueTask InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Endpoint) || string.IsNullOrWhiteSpace(Key))
        {
            Assert.False(
                string.Equals(Environment.GetEnvironmentVariable("COSMOS_TESTS_REQUIRED"), "true", StringComparison.OrdinalIgnoreCase),
                "COSMOS_TESTS_REQUIRED=true but COSMOS_EMULATOR_ENDPOINT / COSMOS_EMULATOR_KEY are not set.");
            Assert.Skip("Cosmos DB emulator not configured (set COSMOS_EMULATOR_ENDPOINT and COSMOS_EMULATOR_KEY).");
        }

        _client = new CosmosClient(Endpoint, Key, new CosmosClientOptions
        {
            Serializer = new CosmosSystemTextJsonSerializer(),
            ConnectionMode = ConnectionMode.Gateway,
            LimitToEndpoint = true,
        });
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is null)
        {
            return;
        }

        try
        {
            await _client.GetDatabase(_databaseName).DeleteAsync().ConfigureAwait(false);
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
        }

        _client.Dispose();
    }

    [Fact]
    public async Task Initializer_creates_an_id_partitioned_container_and_seeds_it_only_once()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);
        await CreateInitializer(repository, seed: true).StartAsync(Ct); // second start must not duplicate

        ContainerProperties properties = (await Client.GetContainer(_databaseName, "Warehouses").ReadContainerAsync(cancellationToken: Ct)).Resource;
        Assert.Equal("/id", properties.PartitionKeyPath);
        Assert.Equal(SampleWarehouseSeed.CreateDefault().Count, (await ReadAllIdsAsync(repository, pageSize: 100)).Count);
    }

    [Fact]
    public async Task Initializer_refuses_a_container_with_a_different_partition_key()
    {
        Database database = (await Client.CreateDatabaseIfNotExistsAsync(_databaseName, cancellationToken: Ct)).Database;
        await database.CreateContainerIfNotExistsAsync("Warehouses", "/name", cancellationToken: Ct);
        var repository = new CosmosWarehouseRepository(Client, CosmosOptions());

        // The 2021 layout: startup must fail fast rather than run with point reads that always miss.
        var error = await Assert.ThrowsAsync<ArgumentException>(
            () => CreateInitializer(repository, seed: false).StartAsync(Ct));

        Assert.Contains("'/name'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetByIdAsync_needs_only_the_id()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);

        Warehouse? found = await repository.GetByIdAsync("wh-krk-01", Ct);
        Warehouse? missing = await repository.GetByIdAsync("does-not-exist", Ct);

        Assert.NotNull(found);
        Assert.Equal("Krakow-North", found.Name);
        Assert.False(string.IsNullOrEmpty(found.ETag));
        Assert.Null(missing);
    }

    [Fact]
    public async Task GetPageAsync_returns_every_warehouse_exactly_once_across_pages()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);

        var pageSizes = new List<int>();
        var ids = new List<string>();
        string? token = null;
        do
        {
            ContinuationPage<Warehouse> page = await repository.GetPageAsync(2, token, Ct);
            pageSizes.Add(page.Items.Count);
            ids.AddRange(page.Items.Select(w => w.Id));
            token = page.ContinuationToken;
            Assert.Equal(page.HasMore, token is not null);
        }
        while (token is not null);

        Assert.All(pageSizes, size => Assert.InRange(size, 0, 2));
        Assert.Equal(SampleWarehouseSeed.CreateDefault().Select(w => w.Id).Order(StringComparer.Ordinal), ids.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task GetPageAsync_rejects_a_garbage_continuation_token_as_a_validation_error()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);

        await Assert.ThrowsAsync<DomainValidationException>(() => repository.GetPageAsync(2, "not-a-real-token", Ct));
    }

    [Fact]
    public async Task ReplaceAsync_enforces_the_ETag()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);
        Warehouse original = (await repository.GetByIdAsync("wh-krk-01", Ct))!;

        original.BuyVehicles([101], "user-a", DateTimeOffset.UtcNow);
        Warehouse saved = await repository.ReplaceAsync(original, original.ETag, Ct);

        Assert.NotEqual(original.ETag, saved.ETag);
        Assert.True(saved.Vehicles.Single(v => v.Id == 101).IsSold);

        Warehouse stale = (await repository.GetByIdAsync("wh-krk-01", Ct))!;
        stale.BuyVehicles([102], "user-a", DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => repository.ReplaceAsync(stale, original.ETag, Ct));
        Assert.False((await repository.GetByIdAsync("wh-krk-01", Ct))!.Vehicles.Single(v => v.Id == 102).IsSold);
    }

    [Fact]
    public async Task GetPurchasesByBuyerAsync_finds_a_buyers_vehicles_across_warehouses()
    {
        CosmosWarehouseRepository repository = await InitializeAsync(seed: true);
        foreach (string warehouseId in new[] { "wh-krk-01", "wh-waw-01" })
        {
            Warehouse warehouse = (await repository.GetByIdAsync(warehouseId, Ct))!;
            int vehicleId = warehouse.Vehicles.First(v => v.Licensed && !v.IsSold).Id;
            warehouse.BuyVehicles([vehicleId], "user-a", DateTimeOffset.UtcNow);
            await repository.ReplaceAsync(warehouse, warehouse.ETag, Ct);
        }

        IReadOnlyList<BuyerPurchase> mine = await repository.GetPurchasesByBuyerAsync("user-a", Ct);
        IReadOnlyList<BuyerPurchase> theirs = await repository.GetPurchasesByBuyerAsync("user-b", Ct);

        Assert.Equal(["wh-krk-01", "wh-waw-01"], mine.Select(p => p.WarehouseId).Order(StringComparer.Ordinal));
        Assert.All(mine, p => Assert.Equal("user-a", p.Vehicle.BuyerId));
        Assert.Empty(theirs);
    }

    [Fact]
    public async Task Api_wired_to_Cosmos_lists_reads_and_buys_with_ETag_concurrency()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Storage:Provider", "Cosmos");
            builder.UseSetting("Storage:SeedSampleData", "true");
            builder.UseSetting("CosmosDb:EndpointUri", Endpoint);
            builder.UseSetting("CosmosDb:AccountKey", Key);
            builder.UseSetting("CosmosDb:DatabaseName", _databaseName);
            builder.UseSetting("CosmosDb:ConnectionMode", "Gateway");
            builder.UseSetting("CosmosDb:LimitToEndpoint", "true");
            builder.UseTestTokens();
        });
        using HttpClient http = factory.CreateClientAs("alice");

        var list = await http.GetFromJsonAsync<ContinuationPage<WarehouseSummaryDto>>("/api/v1/warehouses?pageSize=10", Ct);
        Assert.Equal(SampleWarehouseSeed.CreateDefault().Count, list!.Items.Count);

        using HttpResponseMessage detail = await http.GetAsync(new Uri("/api/v1/warehouses/wh-krk-01", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        string etag = detail.Headers.ETag!.Tag;

        using HttpResponseMessage bought = await BuyAsync(http, etag, 101);
        using HttpResponseMessage stale = await BuyAsync(http, etag, 102);

        Assert.Equal(HttpStatusCode.OK, bought.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpResponseMessage> BuyAsync(HttpClient http, string etag, int vehicleId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/warehouses/wh-krk-01/purchases", UriKind.Relative))
        {
            Content = JsonContent.Create(new BuyWarehouseVehiclesRequest([vehicleId])),
        };
        request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(etag));
        return await http.SendAsync(request, Ct);
    }

    private static async Task<List<string>> ReadAllIdsAsync(CosmosWarehouseRepository repository, int pageSize)
    {
        var ids = new List<string>();
        string? token = null;
        do
        {
            ContinuationPage<Warehouse> page = await repository.GetPageAsync(pageSize, token, Ct);
            ids.AddRange(page.Items.Select(w => w.Id));
            token = page.ContinuationToken;
        }
        while (token is not null);

        return ids;
    }

    private IOptions<CosmosDbOptions> CosmosOptions() => Options.Create(new CosmosDbOptions
    {
        EndpointUri = new Uri(Endpoint!),
        AccountKey = Key!,
        DatabaseName = _databaseName,
        ContainerName = "Warehouses",
    });

    private CosmosSchemaInitializerHostedService CreateInitializer(CosmosWarehouseRepository repository, bool seed) =>
        new(
            Client,
            repository,
            CosmosOptions(),
            Options.Create(new StorageOptions { Provider = StorageOptions.CosmosProvider, SeedSampleData = seed }),
            NullLogger<CosmosSchemaInitializerHostedService>.Instance);

    private async Task<CosmosWarehouseRepository> InitializeAsync(bool seed)
    {
        var repository = new CosmosWarehouseRepository(Client, CosmosOptions());
        await CreateInitializer(repository, seed).StartAsync(Ct);
        return repository;
    }
}
