using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace WarehouseShop.Infrastructure.Options;

public sealed class StorageOptions
{
    public const string SectionName = "Storage";
    public const string InMemoryProvider = "InMemory";
    public const string CosmosProvider = "Cosmos";

    [Required]
    public string Provider { get; init; } = InMemoryProvider;

    public bool SeedSampleData { get; init; } = true;
}

public sealed class CosmosDbOptions
{
    public const string SectionName = "CosmosDb";

    public Uri EndpointUri { get; init; } = new("https://localhost:8081");

    public string AccountKey { get; init; } = string.Empty;

    [Required]
    public string DatabaseName { get; init; } = "WarehouseShop";

    [Required]
    public string ContainerName { get; init; } = "Warehouses";

    /// <summary>
    /// <c>Direct</c> (default, best latency in Azure) or <c>Gateway</c>. The Cosmos DB emulator only
    /// supports <c>Gateway</c>.
    /// </summary>
    public string ConnectionMode { get; init; } = "Direct";

    /// <summary>
    /// Talk only to <see cref="EndpointUri"/> instead of the regional endpoints the account advertises.
    /// Needed for the emulator in Docker, which advertises an address unreachable from other containers.
    /// </summary>
    public bool LimitToEndpoint { get; init; }
}

internal sealed class ValidateCosmosDbOptions(IOptions<StorageOptions> storageOptions) : IValidateOptions<CosmosDbOptions>
{
    private readonly IOptions<StorageOptions> _storageOptions = storageOptions;

    public ValidateOptionsResult Validate(string? name, CosmosDbOptions options)
    {
        if (!string.Equals(_storageOptions.Value.Provider, StorageOptions.CosmosProvider, StringComparison.OrdinalIgnoreCase))
        {
            return ValidateOptionsResult.Success;
        }

        var errors = new List<string>();
        if (options.EndpointUri is null || !options.EndpointUri.IsAbsoluteUri)
        {
            errors.Add("CosmosDb:EndpointUri must be an absolute URI when Storage:Provider is 'Cosmos'.");
        }

        if (string.IsNullOrWhiteSpace(options.AccountKey))
        {
            errors.Add("CosmosDb:AccountKey must be configured via environment variables or user-secrets when Storage:Provider is 'Cosmos'.");
        }

        if (string.IsNullOrWhiteSpace(options.DatabaseName))
        {
            errors.Add("CosmosDb:DatabaseName is required.");
        }

        if (string.IsNullOrWhiteSpace(options.ContainerName))
        {
            errors.Add("CosmosDb:ContainerName is required.");
        }

        if (!Enum.TryParse<Microsoft.Azure.Cosmos.ConnectionMode>(options.ConnectionMode, ignoreCase: true, out _))
        {
            errors.Add("CosmosDb:ConnectionMode must be 'Direct' or 'Gateway'.");
        }

        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors);
    }
}
