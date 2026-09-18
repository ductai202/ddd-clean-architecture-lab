# Observability

The lab uses framework primitives so instrumentation remains portable when the modular monolith later becomes distributed.

## Correlation and logs

`CorrelationIdMiddleware` accepts a bounded ASCII `X-Correlation-ID` or generates one. The value is returned on every response and placed in an `ILogger` scope. Error responses contain the same correlation ID. Logs must not contain payment tokens, raw request bodies, or provider secrets.

## Tracing

`OrderLabTelemetry.ActivitySource` creates spans for outbox dispatch, integration-event routing, and payment outcome verification. Event type and bounded context are useful tags. Raw payment data and uncontrolled high-cardinality metric labels are excluded.

## Metrics

`OrderLabTelemetry.Meter` currently provides:

- `orderlab.outbox.dispatched`
- `orderlab.outbox.retries`
- `orderlab.outbox.dispatch.duration`

Ordering, Payment, and Inventory dispatchers record their own context. The payment verification worker records verification activity. Exporters such as OTLP, Prometheus, Jaeger, Grafana, and Seq are intentionally deferred.

## Worker health

`OutboxBackgroundService` records cycle start, last successful cycle, and a bounded last error summary in `WorkerHealthState`. Readiness reports the snapshot and uses a two-minute stale threshold for local diagnostics. Tests should use state transitions rather than sleeping.

## Production boundary

The lab currently has built-in `ILogger`, `ActivitySource`, `Meter`, correlation IDs, and health probes. A production deployment still needs configured exporters, dashboards, alerts, retention policies, and trace context propagation across a real transport.
