using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Payment.Application.Payments;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Contracts.Events;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;
using PaymentAttemptStatus = OrderLab.Payment.Domain.Payments.PaymentStatus;
using OrderLab.Payment.Infrastructure.Providers;

namespace OrderLab.Payment.Application.Tests;

public sealed class DeterministicPaymentProviderTests
{
    [Fact]
    public async Task Authorize_maps_card_ok_to_an_authorized_outcome()
    {
        var provider = new DeterministicPaymentProvider();

        var outcome = await provider.Authorize(
            new PaymentAuthorizationRequest(Guid.NewGuid(), new Money(50m, "USD"), "card-ok"),
            CancellationToken.None);

        Assert.Equal(PaymentAuthorizationStatus.Authorized, outcome.Status);
        Assert.False(string.IsNullOrWhiteSpace(outcome.ProviderAttemptId));
    }

    [Theory]
    [InlineData("card-declined", PaymentAuthorizationStatus.Declined)]
    [InlineData("card-timeout", PaymentAuthorizationStatus.OutcomeUnknown)]
    public async Task Authorize_maps_synthetic_token_to_expected_outcome(
        string paymentToken,
        PaymentAuthorizationStatus expectedStatus)
    {
        var provider = new DeterministicPaymentProvider();

        var outcome = await provider.Authorize(
            new PaymentAuthorizationRequest(Guid.NewGuid(), new Money(50m, "USD"), paymentToken),
            CancellationToken.None);

        Assert.Equal(expectedStatus, outcome.Status);
    }

    [Fact]
    public async Task Verify_reuses_the_existing_attempt_without_reauthorizing()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        payment.RecordOutcomeUnknown("provider-attempt-1");
        var provider = new RecordingPaymentProvider();
        var handler = new VerifyPaymentHandler(provider);

        await handler.Handle(payment, CancellationToken.None);

        Assert.Equal(0, provider.AuthorizeCallCount);
        Assert.Equal(1, provider.VerifyCallCount);
        Assert.Equal(PaymentAttemptStatus.Authorized, payment.Status);
    }

    [Fact]
    public async Task Authorize_creates_an_attempt_and_enqueues_an_authorized_event()
    {
        var paymentRepository = new RecordingPaymentRepository();
        var outbox = new RecordingOutbox();
        var handler = new AuthorizePaymentHandler(
            new DeterministicPaymentProvider(),
            paymentRepository,
            outbox);
        var orderId = Guid.NewGuid();

        var paymentId = await handler.Handle(
            new AuthorizePaymentCommand(orderId, new Money(50m, "USD"), "card-ok", []),
            CancellationToken.None);

        Assert.Equal(paymentId, paymentRepository.Payment!.Id);
        Assert.Equal(PaymentAttemptStatus.Authorized, paymentRepository.Payment.Status);
        var integrationEvent = Assert.IsType<PaymentAuthorizedV1>(Assert.Single(outbox.Events));
        Assert.Equal(paymentId, integrationEvent.PaymentId);
        Assert.Equal(orderId, integrationEvent.OrderId);
    }

    [Fact]
    public async Task Authorize_records_an_unknown_outcome_and_enqueues_verification_event()
    {
        var paymentRepository = new RecordingPaymentRepository();
        var outbox = new RecordingOutbox();
        var handler = new AuthorizePaymentHandler(
            new DeterministicPaymentProvider(),
            paymentRepository,
            outbox);

        await handler.Handle(
            new AuthorizePaymentCommand(Guid.NewGuid(), new Money(50m, "USD"), "card-timeout", []),
            CancellationToken.None);

        Assert.Equal(PaymentAttemptStatus.OutcomeUnknown, paymentRepository.Payment!.Status);
        Assert.IsType<PaymentOutcomeUnknownV1>(Assert.Single(outbox.Events));
    }

    [Fact]
    public async Task Authorize_records_a_decline_and_enqueues_a_declined_event()
    {
        var paymentRepository = new RecordingPaymentRepository();
        var outbox = new RecordingOutbox();
        var handler = new AuthorizePaymentHandler(
            new DeterministicPaymentProvider(),
            paymentRepository,
            outbox);

        await handler.Handle(
            new AuthorizePaymentCommand(Guid.NewGuid(), new Money(50m, "USD"), "card-declined", []),
            CancellationToken.None);

        Assert.Equal(PaymentAttemptStatus.Declined, paymentRepository.Payment!.Status);
        Assert.IsType<PaymentDeclinedV1>(Assert.Single(outbox.Events));
    }

    private sealed class RecordingPaymentProvider : IPaymentProvider
    {
        public int AuthorizeCallCount { get; private set; }

        public int VerifyCallCount { get; private set; }

        public Task<PaymentAuthorizationOutcome> Authorize(
            PaymentAuthorizationRequest request,
            CancellationToken cancellationToken)
        {
            AuthorizeCallCount++;
            return Task.FromResult(new PaymentAuthorizationOutcome(
                "provider-attempt-1",
                PaymentAuthorizationStatus.Authorized));
        }

        public Task<PaymentAuthorizationOutcome> Verify(
            string providerAttemptId,
            CancellationToken cancellationToken)
        {
            VerifyCallCount++;
            return Task.FromResult(new PaymentAuthorizationOutcome(
                providerAttemptId,
                PaymentAuthorizationStatus.Authorized));
        }

        public Task Void(string providerAttemptId, Guid operationId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task Refund(string providerAttemptId, Guid operationId, Money amount, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RecordingPaymentRepository : IPaymentRepository
    {
        public PaymentAttempt? Payment { get; private set; }

        public Task Add(PaymentAttempt payment, CancellationToken cancellationToken)
        {
            Payment = payment;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingOutbox : IIntegrationEventOutbox
    {
        public List<IntegrationEvent> Events { get; } = [];

        public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}