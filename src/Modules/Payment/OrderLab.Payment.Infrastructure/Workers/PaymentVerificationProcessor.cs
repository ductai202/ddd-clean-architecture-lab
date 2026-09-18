using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Observability;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Domain.Payments;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Payment.Infrastructure.Workers;

public sealed class PaymentVerificationProcessor(PaymentDbContext database, IPaymentProvider paymentProvider)
{
    public async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        var paymentIds = await database.Payments
            .Where(payment => payment.Status == PaymentStatus.OutcomeUnknown)
            .Select(payment => payment.Id)
            .ToListAsync(cancellationToken);

        foreach (var paymentId in paymentIds)
        {
            using var activity = OrderLabTelemetry.ActivitySource.StartActivity("payment.verify");
            activity?.SetTag("payment.status", PaymentStatus.OutcomeUnknown.ToString());
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var payment = await database.Payments.SingleOrDefaultAsync(
                candidate => candidate.Id == paymentId,
                cancellationToken);
            if (payment is null || payment.Status != PaymentStatus.OutcomeUnknown)
            {
                await transaction.RollbackAsync(cancellationToken);
                continue;
            }

            var workflow = await database.ReservationWorkflows
                .Include(candidate => candidate.ExpectedReservations)
                .SingleAsync(candidate => candidate.PaymentId == payment.Id, cancellationToken);
            var outcome = await paymentProvider.Verify(payment.ProviderAttemptId!, cancellationToken);
            if (outcome.Status != PaymentAuthorizationStatus.Authorized)
            {
                throw new InvalidOperationException("Verification did not resolve to authorization.");
            }

            payment.RecordVerifiedAuthorized(outcome.ProviderAttemptId);
            OrderLabTelemetry.PaymentVerificationsResolved.Add(1);
            if (payment.CancellationOperationId is { } cancellationOperationId)
            {
                await paymentProvider.Void(payment.ProviderAttemptId!, cancellationOperationId, cancellationToken);
                payment.Void(cancellationOperationId);
                database.OutboxMessages.Add(OutboxMessage.Create(new PaymentCancellationSettledV1(
                    Guid.NewGuid(), DateTimeOffset.UtcNow, payment.Id, payment.OrderId)));
            }
            else
            {
                database.OutboxMessages.Add(OutboxMessage.Create(new PaymentAuthorizedV1(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    payment.Id,
                    payment.OrderId,
                    payment.ProviderAttemptId!,
                    workflow.ExpectedReservations
                        .Select(item => new AuthorizedOrderItemV1(item.Sku, item.Quantity))
                        .ToArray())));
            }

            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }
}