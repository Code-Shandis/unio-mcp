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
