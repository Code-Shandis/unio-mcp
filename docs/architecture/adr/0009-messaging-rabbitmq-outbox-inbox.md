# ADR-0009: Inter-plane messaging — RabbitMQ with transactional outbox and idempotent inbox

- Status: Accepted
- Date: 2026-12-15

## Context
Control→Runtime configuration must be reliable (no loss, no duplicate side effects, no dependence on both sides being up) and must not couple the planes.

## Decision
- **Broker:** RabbitMQ. Topic exchange `unio.control.events`; Runtime owns a durable **quorum queue** with `x-delivery-limit=5` and a dead-letter exchange/queue. Both planes idempotently declare the topology so the queue exists before the first publish (a topic exchange drops unroutable messages).
- **Producer:** transactional **outbox** (`outbox_message`, written in the same EF transaction as the change by `OutboxInterceptor`); the relay publishes with publisher confirms and `mandatory`, using `FOR UPDATE SKIP LOCKED`. At-least-once.
- **Consumer:** **inbox** (`runtime.inbox_message`, `ON CONFLICT DO NOTHING`) + version-guarded upsert in one transaction ⇒ duplicates and reordering are harmless.
- **Failure policy:** bad signature, malformed, unsupported version or invalid content ⇒ reject to DLQ immediately; transient errors ⇒ requeue until the delivery limit ⇒ DLQ.
- **Envelope:** `MessageEnvelope` (id, type, version, tenant, correlation id, W3C traceparent, payload); routing key `type.vN`; body HMAC-SHA256 signed (`x-unio-signature`).
- **Payloads are full snapshots** (not deltas) so a lost or reordered message heals on the next one.
- Retrying EF execution strategies only allow user transactions inside `CreateExecutionStrategy().ExecuteAsync`; both the relay and the consumer do this with a fresh context per attempt (a bug found by the integration tests).

## Consequences
- Delivery is at-least-once; correctness relies on idempotency, which is tested.
- `outbox_message` grows: a retention job for published rows is still needed.
- The HMAC key is shared by both planes; it must come from a vault and be rotatable (not yet implemented). Per-plane broker credentials/ACLs and TLS are the next hardening step.
- DLQ messages need an operator workflow (inspection/replay UI) — not yet built.

## Runtime → Control direction (increment B)
- Mirror image: the runtime writes acks to `runtime.outbox_message` in the same transaction as the configuration upsert (an ack exists iff the config was applied); its relay publishes to `unio.runtime.events`; Control owns the consuming quorum queue `unio.control.runtime-events` with its own DLX/DLQ and delivery limit.
- Control dedupes via `control_inbox_message` and applies a version-guarded upsert; the tenant is set transaction-locally (`set_config(..., true)`) so RLS applies to the write.
- A "stale" config still produces an ack carrying the version the runtime actually holds, so Control converges even if an earlier ack was lost.
- Worker status is latest-wins telemetry: published directly (not outboxed), guarded by `reported_at`, with online/offline judged by Control's own clock (`last_seen_at`), never the worker's.
- Tenants see only aggregate worker counts; instance ids are not exposed through the tenant API.
