using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WarehouseShop.Infrastructure.Options;

namespace WarehouseShop.Infrastructure.Persistence;

public sealed partial class CosmosSchemaInitializerHostedService(
    CosmosClient cosmosClient,
    IOptions<CosmosDbOptions> options,
    ILogger<CosmosSchemaInitializerHostedService> logger)
    : IHostedService
{
    private readonly CosmosClient _cosmosClient = cosmosClient ?? throw new ArgumentNullException(nameof(cosmosClient));
    private readonly IOptions<CosmosDbOptions> _options = options ?? throw new ArgumentNullException(nameof(options));
    private readonly ILogger<CosmosSchemaInitializerHostedService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        CosmosDbOptions opts = _options.Value;
        LogInitializing(_logger, opts.DatabaseName, opts.ContainerName, opts.PartitionKeyPath);

        DatabaseResponse database = await _cosmosClient
            .CreateDatabaseIfNotExistsAsync(opts.DatabaseName, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        await database.Database
            .CreateContainerIfNotExistsAsync(opts.ContainerName, opts.PartitionKeyPath, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ensuring Cosmos DB database {DatabaseName} and container {ContainerName} with partition key {PartitionKeyPath}")]
    private static partial void LogInitializing(ILogger logger, string databaseName, string containerName, string partitionKeyPath);
}
