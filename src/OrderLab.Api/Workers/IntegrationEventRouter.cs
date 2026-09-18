using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Observability;

namespace OrderLab.Api.Workers;

public sealed class IntegrationEventRouter(IServiceProvider services)
{
    public async Task Dispatch(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        using var activity = OrderLabTelemetry.ActivitySource.StartActivity("integration_event.route");
        activity?.SetTag("messaging.event_type", integrationEvent.GetType().Name);
        var handlerType = typeof(IIntegrationEventHandler<>).MakeGenericType(integrationEvent.GetType());
        var handlers = services.GetServices(handlerType).ToList();
        if (handlers.Count == 0)
        {
            throw new InvalidOperationException($"No handler is registered for '{integrationEvent.GetType().Name}'.");
        }

        var handleMethod = handlerType.GetMethod(nameof(IIntegrationEventHandler<IntegrationEvent>.Handle))
            ?? throw new InvalidOperationException("Integration event handler does not expose Handle.");
        foreach (var handler in handlers)
        {
            try
            {
                var task = (Task?)handleMethod.Invoke(handler, [integrationEvent, cancellationToken])
                    ?? throw new InvalidOperationException("Integration event handler did not return a task.");
                await task;
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }
    }
}