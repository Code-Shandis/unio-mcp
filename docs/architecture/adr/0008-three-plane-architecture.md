# ADR-0008: Three-plane architecture (Control · Runtime · Observability)

- Status: Accepted (implementation incremental — see docs/architecture/01-three-plane-architecture.md)
- Date: 2026-12-15

## Context
Administration, execution and monitoring have different scaling, availability and security needs. A control-plane restart or
outage must not stop running executions; telemetry outages must not fail execution; and a compromised execution worker must not be able to alter governance data.
The spec is `docs/fundamentals/layers.md`.

## Decision
Three planes with enforced boundaries, not three folders:
1. **Code boundary** — `UNIO.Runtime*` may reference only `UNIO.Contracts`, `UNIO.Messaging` and `UNIO.Shared`; the Control assemblies may not reference Runtime. Enforced by `PlaneBoundaryTests`.
2. **Data boundary** — Runtime persists to its own PostgreSQL schema (`runtime`) under its own role (`unio_runtime`) that has no privileges on control tables (tested). Control data reaches Runtime only as published, versioned messages that Runtime stores in its own read model.
3. **Communication boundary** — durable messaging (RabbitMQ) with outbox/inbox; Redis is never the transport for critical events.
4. **Deployment boundary** — separate images and processes (`unio-api`, `unio-control-workers`, `unio-runtime`), separate migration jobs.
5. **Failure boundary** — Runtime serves from persisted configuration when Control or the broker is down; Control accepts changes when the broker is down (outbox); observability is fire-and-forget.

The existing modular monolith remains the Control plane; nothing is renamed or removed.

## Consequences
- Runtime configuration is eventually consistent; each snapshot carries `ConfigVersion` so consumers apply only newer versions.
- More processes and a broker to operate; accepted in exchange for isolation and independent scaling.
- Future runtime components (gateway, tool/agent/workflow workers) join the Runtime plane behind the same rules; each adds its own contract version.
- Not yet done: Runtime→Control acknowledgements, service-to-service identity, mTLS, per-plane broker ACLs, Kubernetes namespaces/NetworkPolicies.
