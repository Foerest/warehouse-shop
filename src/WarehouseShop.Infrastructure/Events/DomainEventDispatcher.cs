using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WarehouseShop.Application.Common;
using WarehouseShop.Domain.Events;

namespace WarehouseShop.Infrastructure.Events;

public sealed partial class DomainEventDispatcher(
    IServiceProvider serviceProvider,
    ILogger<DomainEventDispatcher> logger)
    : IDomainEventDispatcher
{
    private readonly IServiceProvider _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    private readonly ILogger<DomainEventDispatcher> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvents);

        foreach (IDomainEvent domainEvent in domainEvents)
        {
            Type eventType = domainEvent.GetType();
            LogDispatching(_logger, eventType.Name);

            Type handlerType = typeof(IDomainEventSubscriber<>).MakeGenericType(eventType);
            IEnumerable<object?> handlers = _serviceProvider.GetServices(handlerType);

            foreach (object? handler in handlers)
            {
                if (handler is null)
                {
                    continue;
                }

                var task = (Task)handlerType
                    .GetMethod(nameof(IDomainEventSubscriber<IDomainEvent>.HandleAsync))!
                    .Invoke(handler, [domainEvent, cancellationToken])!;

                await task.ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Dispatching domain event {EventType}")]
    private static partial void LogDispatching(ILogger logger, string eventType);
}

public sealed partial class VehiclePurchasedAuditHandler(
    ILogger<VehiclePurchasedAuditHandler> logger)
    : IDomainEventSubscriber<VehiclePurchasedDomainEvent>
{
    private readonly ILogger<VehiclePurchasedAuditHandler> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public Task HandleAsync(VehiclePurchasedDomainEvent domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        LogPurchased(
            _logger,
            domainEvent.WarehouseId,
            domainEvent.VehicleId,
            domainEvent.Make,
            domainEvent.Model,
            domainEvent.Price);

        return Task.CompletedTask;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Recorded vehicle purchase in warehouse {WarehouseId}: vehicle {VehicleId} ({Make} {Model}) for {Price}")]
    private static partial void LogPurchased(
        ILogger logger,
        string warehouseId,
        int vehicleId,
        string make,
        string model,
        decimal price);
}
