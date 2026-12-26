# Observability runbook (PRD-201 / PRD-102)

This runbook covers structured logs, correlation IDs, OpenTelemetry and health probes for
`Construction.Api` and `Construction.Worker`.

## 1. Structured JSON logs

- In **Development** both hosts keep the default human-readable console logging.
- In every **non-Development** environment both hosts replace the console logger with the JSON
  console formatter (`AddJsonConsole`) with `IncludeScopes = true` and UTC timestamps
  (`yyyy-MM-ddTHH:mm:ss.fffZ`).
- Scopes are emitted in the `Scopes` array. The standard keys are:
  - `correlation_id` - one value per request or outbox message.
  - `tenant_id` - present on authenticated API requests and on outbox dispatch.
  - `outbox.message_id`, `outbox.event_type` - present during Worker outbox dispatch.

Example (one line per event):

```json
{"Timestamp":"2026-12-26T10:15:00.123Z","EventId":0,"LogLevel":"Information","Category":"Construction.Api.Telemetry","Message":"...","Scopes":[{"correlation_id":"6f1c...","tenant_id":"2b7a..."}]}
```

## 2. Correlation IDs

- Header: `X-Correlation-ID` (sent and echoed on every API response; exposed to browsers via CORS).
- Accepted values: 1 to 64 characters from `A-Z`, `a-z`, `0-9`, `-`, `_`, `.`.
- Missing, malformed or oversized values are replaced with a new UUID (32 hex characters).
- The resolved value is attached to `Activity.Current` as the tag `correlation_id` (and baggage),
  and is written to the request logging scope.
- API -> Outbox: when a request publishes an outbox event without an explicit correlation ID and
  the request correlation ID is a UUID, `EfOutboxWriter` stores it as `platform.outbox.correlation_id`.
  Explicit correlation IDs passed by callers always win.
- Outbox -> Worker: `OutboxDispatcher` starts an `outbox.dispatch` activity on the
  `Construction.Platform` activity source with tags `correlation_id`, `tenant_id`,
  `outbox.message_id` and `outbox.event_type`, and writes the same values to the logging scope.
  The dispatch activity is linked to the request trace through the stored correlation ID; the
  outbox schema has no separate traceparent column.

## 3. Health probes (`Construction.Api`)

| Endpoint | Purpose | Success | Failure |
|---|---|---|---|
| `GET /health` | Existing liveness endpoint (unchanged, backward compatible) | `200 {"status":"ok"}` | - |
| `GET /health/live` | Process liveness; always 200 while the host is running | `200 {"status":"ok"}` | host down |
| `GET /health/ready` | Readiness; runs PostgreSQL `SELECT 1` on `ConnectionStrings:Default` with a 2 s timeout | `200 {"status":"ready"}` | `503 {"status":"not_ready"}` |

Health responses contain no connection strings, passwords or exception text. All three endpoints
are anonymous and carry `ModuleCodeEndpointMetadata("platform")` like the existing `/health`.

## 4. OpenTelemetry

Both hosts register OpenTelemetry through:
- Activity source: `Construction.Platform`
- Meter: `Construction.Platform`
- Api instrumentation: ASP.NET Core + HttpClient (tracing and metrics) + runtime metrics.
- Worker instrumentation: HttpClient (tracing and metrics) + runtime metrics.

Environment variables:

| Variable | Meaning | Default |
|---|---|---|
| `OTEL_EXPORTER_OTLP_ENDPOINT` | OTLP collector endpoint. When unset or empty, no exporter is registered and the host starts normally without sending data. | unset (no exporter) |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | Standard OTLP protocol (`grpc` or `http/protobuf`), read by the OTLP exporter. | SDK default (`grpc`) |
| `OTEL_SERVICE_NAME` | `service.name` resource attribute. | `construction-api` / `construction-worker` |
| `OTEL_EXPORTER_OTLP_HEADERS` | Optional exporter headers, read by the OTLP exporter. | unset |

Custom metrics (meter `Construction.Platform`):

| Metric | Type | Labels | Meaning |
|---|---|---|---|
| `outbox_lag_seconds` | gauge | - | Age in seconds of the oldest pending outbox message, refreshed on every dispatcher tick. |
| `outbox_dead_count` | gauge | - | Number of outbox rows with `dead_at` set, refreshed on every dispatcher tick. |
| `job_executions_total` | counter | `job`, `status` | Job executions (`status`: `succeeded`, `failed`, `timed_out`, `skipped`). |
| `job_execution_duration_seconds` | histogram | `job`, `status` | Job execution duration in seconds. |
| `job_failures_total` | counter | `job`, `status` | Job executions that failed or timed out. |

## 5. Suggested alert thresholds

| Signal | Warning | Critical / page |
|---|---|---|
| `outbox_lag_seconds` | > 300 s (5 min) for 5 min | > 900 s (15 min) for 5 min |
| `outbox_dead_count` | > 0 (ticket) | increase > 0 (page) |
| Readiness failure | `GET /health/ready` returns 503 for 2 consecutive probes (10 s) | 3 consecutive probes or > 1 min |
| Job failure rate | `rate(job_failures_total[15m]) / rate(job_executions_total[15m]) > 0.05` | > 0.20 for 10 min |
| Correlation log field | `correlation_id` missing from API request logs (deployment regression) | - |
