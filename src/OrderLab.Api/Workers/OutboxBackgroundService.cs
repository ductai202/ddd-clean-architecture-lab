using OrderLab.Payment.Infrastructure.Workers;
using OrderLab.Api.Diagnostics;

namespace OrderLab.Api.Workers;

public sealed class OutboxBackgroundService(IServiceScopeFactory scopeFactory, ILogger<OutboxBackgroundService> logger, WorkerHealthState healthState)
    : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            healthState.MarkCycleStarted(DateTimeOffset.UtcNow);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
                await dispatcher.DispatchPendingMessages(stoppingToken);
                var paymentVerificationProcessor = scope.ServiceProvider.GetRequiredService<PaymentVerificationProcessor>();
                await paymentVerificationProcessor.ProcessPendingAsync(stoppingToken);
                var paymentDispatcher = scope.ServiceProvider.GetRequiredService<PaymentOutboxDispatcher>();
                await paymentDispatcher.DispatchPendingMessages(stoppingToken);
                var inventoryDispatcher = scope.ServiceProvider.GetRequiredService<InventoryOutboxDispatcher>();
                await inventoryDispatcher.DispatchPendingMessages(stoppingToken);
                healthState.MarkCycleSucceeded(DateTimeOffset.UtcNow);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                healthState.MarkCycleFailed(exception.Message);
                logger.LogError(exception, "Outbox dispatch iteration failed.");
            }
        }
    }
}