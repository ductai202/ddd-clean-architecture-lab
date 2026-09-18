using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace OrderLab.BuildingBlocks.Observability;

public static class OrderLabTelemetry
{
    public const string ServiceName = "OrderLab";

    public static readonly ActivitySource ActivitySource = new(ServiceName);

    public static readonly Meter Meter = new(ServiceName);

    public static readonly Counter<long> OutboxDispatched =
        Meter.CreateCounter<long>("orderlab.outbox.dispatched", unit: "messages");

    public static readonly Counter<long> OutboxRetries =
        Meter.CreateCounter<long>("orderlab.outbox.retries", unit: "messages");

    public static readonly Counter<long> PaymentVerificationsResolved =
        Meter.CreateCounter<long>("orderlab.payment.verifications.resolved", unit: "operations");

    public static readonly Histogram<double> OutboxDispatchDuration =
        Meter.CreateHistogram<double>("orderlab.outbox.dispatch.duration", unit: "ms");
}