# Diagnostics

The lab exposes bounded, read-only operational views. Diagnostic endpoints require a local `operator` or `admin` actor.

## Endpoints

- `GET /diagnostics/outbox/pending`
- `GET /diagnostics/outbox/failed`
- `GET /diagnostics/orders/{orderId}`
- `GET /diagnostics/ordering/inbox`
- `GET /diagnostics/ordering/audit`
- `GET /health/live`
- `GET /health/ready`

Outbox endpoints support `context`, `eventType`, `orderId`, `page`, and `pageSize`. Page size is clamped to 100 and each context query is capped at 500 rows. Inbox and audit views use the same bounded pagination.

Order diagnostics include order status, fulfillment flags, item snapshots, payment status/provider attempt ID, and payment reservation workflow. They do not include payment tokens or raw event payloads.

Audit diagnostics include action, actor ID/role, order ID, correlation ID, and timestamp. Audit entries intentionally exclude request bodies, payment tokens, and idempotency keys.

Readiness checks Catalog, Ordering, Payment, and Inventory database contexts and includes a bounded worker heartbeat snapshot. Liveness does not access a database. A missing or stale worker heartbeat is visible in the response without exposing exception details.

Example local request:

```powershell
curl.exe http://localhost:5000/diagnostics/orders/{orderId} `
  -H "X-Actor-Id: ops-1" `
  -H "X-Actor-Role: operator" `
  -H "X-Correlation-ID: diag-001"
```

Local actor headers are a development-only mechanism. Production should use JWT/OIDC and a real operator claim.
