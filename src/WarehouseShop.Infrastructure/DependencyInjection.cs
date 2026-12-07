using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using WarehouseShop.Application.Common;
using WarehouseShop.Application.Warehouses;
using WarehouseShop.Domain.Events;
using WarehouseShop.Infrastructure.Events;
using WarehouseShop.Infrastructure.Options;
using WarehouseShop.Infrastructure.Persistence;

namespace WarehouseShop.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<StorageOptions>()
            .Bind(configuration.GetSection(StorageOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<CosmosDbOptions>()
            .Bind(configuration.GetSection(CosmosDbOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<CosmosDbOptions>, ValidateCosmosDbOptions>();

        StorageOptions storageConfig = configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>()
            ?? new StorageOptions();

        if (string.Equals(storageConfig.Provider, StorageOptions.CosmosProvider, StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton(serviceProvider =>
            {
                CosmosDbOptions cosmosOptions = serviceProvider.GetRequiredService<IOptions<CosmosDbOptions>>().Value;
                var clientOptions = new CosmosClientOptions
                {
                    Serializer = new CosmosSystemTextJsonSerializer(),
                    ConnectionMode = Enum.Parse<ConnectionMode>(cosmosOptions.ConnectionMode, ignoreCase: true),
                    LimitToEndpoint = cosmosOptions.LimitToEndpoint,
                };
                return new CosmosClient(cosmosOptions.EndpointUri.ToString(), cosmosOptions.AccountKey, clientOptions);
            });

            services.AddSingleton<CosmosWarehouseRepository>();
            services.AddSingleton<IWarehouseRepository>(sp => sp.GetRequiredService<CosmosWarehouseRepository>());
            services.AddHostedService<CosmosSchemaInitializerHostedService>();
        }
        else
        {
            services.AddSingleton<IWarehouseRepository>(serviceProvider =>
            {
                StorageOptions opts = serviceProvider.GetRequiredService<IOptions<StorageOptions>>().Value;
                return new InMemoryWarehouseRepository(opts.SeedSampleData ? SampleWarehouseSeed.CreateDefault() : null);
            });
        }

        services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();
        services.AddScoped<IDomainEventSubscriber<VehiclePurchasedDomainEvent>, VehiclePurchasedAuditHandler>();

        services.AddScoped<IQueryHandler<GetWarehousesPageQuery, ContinuationPage<WarehouseSummaryDto>>, GetWarehousesPageHandler>();
        services.AddScoped<IQueryHandler<GetWarehouseByIdQuery, WarehouseDetailDto>, GetWarehouseByIdHandler>();
        services.AddScoped<ICommandHandler<BuyWarehouseVehiclesCommand, PurchaseReceiptDto>, BuyWarehouseVehiclesHandler>();
        services.AddScoped<IQueryHandler<GetMyPurchasesQuery, IReadOnlyList<MyPurchaseDto>>, GetMyPurchasesHandler>();

        return services;
    }
}
