using OrderLab.Payment.Infrastructure.Workers;

namespace OrderLab.Api.Workers;

public sealed class OutboxBackgroundService(IServiceScopeFactory scopeFactory, ILogger<OutboxBackgroundService> logger)
    : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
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
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox dispatch iteration failed.");
            }
        }
    }
}