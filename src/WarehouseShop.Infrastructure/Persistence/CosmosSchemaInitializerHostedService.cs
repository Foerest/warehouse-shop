using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WarehouseShop.Infrastructure.Options;

namespace WarehouseShop.Infrastructure.Persistence;

/// <summary>
/// Creates the database and container on startup and, when <see cref="StorageOptions.SeedSampleData"/> is on,
/// loads the sample warehouses into an empty container so a fresh Cosmos (or emulator) setup is usable.
/// </summary>
public sealed partial class CosmosSchemaInitializerHostedService(
    CosmosClient cosmosClient,
    CosmosWarehouseRepository repository,
    IOptions<CosmosDbOptions> options,
    IOptions<StorageOptions> storageOptions,
    ILogger<CosmosSchemaInitializerHostedService> logger)
    : IHostedService
{
    private readonly CosmosClient _cosmosClient = cosmosClient ?? throw new ArgumentNullException(nameof(cosmosClient));
    private readonly CosmosWarehouseRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    private readonly IOptions<CosmosDbOptions> _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly IOptions<StorageOptions> _storageOptions = storageOptions ?? throw new ArgumentNullException(nameof(storageOptions));
    private readonly ILogger<CosmosSchemaInitializerHostedService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        CosmosDbOptions opts = _options.Value;
        LogInitializing(_logger, opts.DatabaseName, opts.ContainerName, CosmosWarehouseRepository.PartitionKeyPath);

        DatabaseResponse database = await _cosmosClient
            .CreateDatabaseIfNotExistsAsync(opts.DatabaseName, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        // If the container already exists with another partition key (e.g. the 2021 '/name'), the SDK throws
        // ArgumentException here, so startup fails fast instead of every point read missing.
        await database.Database
            .CreateContainerIfNotExistsAsync(opts.ContainerName, CosmosWarehouseRepository.PartitionKeyPath, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (_storageOptions.Value.SeedSampleData && await _repository.IsEmptyAsync(cancellationToken).ConfigureAwait(false))
        {
            IReadOnlyList<Domain.Entities.Warehouse> seed = SampleWarehouseSeed.CreateDefault();
            foreach (Domain.Entities.Warehouse warehouse in seed)
            {
                await _repository.UpsertAsync(warehouse, cancellationToken).ConfigureAwait(false);
            }

            LogSeeded(_logger, seed.Count);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ensuring Cosmos DB database {DatabaseName} and container {ContainerName} with partition key {PartitionKeyPath}")]
    private static partial void LogInitializing(ILogger logger, string databaseName, string containerName, string partitionKeyPath);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeded {Count} sample warehouses into an empty container")]
    private static partial void LogSeeded(ILogger logger, int count);
}
