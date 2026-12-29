# UNIO MCP — Three-Plane Architecture (Control · Runtime · Observability)

Source requirement: [`docs/fundamentals/layers.md`](../fundamentals/layers.md). Decisions: ADR-0008 (planes), ADR-0009 (messaging).
Status of every item is tracked in [`../CHECKLIST.md`](../CHECKLIST.md) — this document describes the *target* and marks what exists.

## 1. Where each plane lives

| Component | Plane | Notes |
|---|---|---|
| `src/backend/control` (`unio-api`) | Control | REST, JWT, Problem Details; domain and use cases for registration and governance |
| `src/backend/control` (`unio-control-workers`, `bin/workers`) | Control | Outbox relay, runtime-events consumer, retention |
| `src/backend/runtime` (`unio-runtime`, `bin/runtime`) | Runtime | Config consumer, ack relay, MCP gateway and health probes |
| `src/backend/gems/unio_contracts` | Boundary | Versioned message contracts, no dependencies |
| `src/backend/gems/unio_platform` | Shared plumbing | Broker topology, signing, outbox/consumer loops, health, metrics, network policy; no business rules |
| `infrastructure/monitoring/*`, `/metrics`, health checks | Observability | Collector → Tempo/Loki, Prometheus, Alertmanager, Grafana |
| `src/frontend/unio-web` | Control (UI for all planes) | Navigation grouped by plane |

Still missing: execution workers, agent/tool/workflow engines and process isolation (Runtime); analytics and audit reporting (Observability); service-to-service auth, mTLS and vault (security); Helm/Kubernetes and per-plane pipelines (deployment).

## 2. Target architecture

```mermaid
flowchart TB
  subgraph CP["CONTROL PLANE — decide · configure · govern"]
    UI[unio-admin-frontend] --> API[unio-api]
    API --> CDB[(Control PostgreSQL<br/>schema public)]
    CW[unio-control-workers<br/>outbox relay] --> CDB
  end
  subgraph RP["RUNTIME PLANE — execute · process · orchestrate"]
    GW[unio-mcp-gateway]
    AW[unio-agent-workers]
    TW[unio-tool-workers]
    WW[unio-workflow-workers]
    RDB[(Runtime PostgreSQL<br/>schema runtime, own role)]
    GW & AW & TW & WW --> RDB
  end
  subgraph OP["OBSERVABILITY PLANE — monitor · analyse · detect · report"]
    OTEL[OTel Collector] --> PROM[Prometheus] --> GRAF[Grafana]
    OTEL --> LOKI[Loki]
    OTEL --> TEMPO[Tempo]
    PROM --> AM[Alertmanager]
  end
  MQ{{RabbitMQ}}
  CW -- "config, policy, commands (signed, versioned)" --> MQ -- "consume (idempotent inbox)" --> RP
  RP -- "status, acks, capacity" --> MQ -- "consume" --> CP
  CP -. "OTLP: admin & audit events" .-> OTEL
  RP -. "metrics (scraped)" .-> OTEL
```

Rules: Control never executes long-running work. Runtime never writes control tables and keeps executing when Control is down (it works from its own persisted configuration). Observability is write-only from the others' perspective: its outage never fails execution, and it cannot change configuration or run tools.

## 3. Deployment topology

```mermaid
flowchart LR
  subgraph ns-control["k8s namespace: unio-control"]
    A[unio-api] ; F[unio-admin-frontend] ; C[unio-control-workers]
  end
  subgraph ns-runtime["k8s namespace: unio-runtime (own quotas, NetworkPolicy: restricted egress)"]
    G[unio-mcp-gateway] ; AG[unio-agent-workers] ; T[unio-tool-workers] ; W[unio-workflow-workers]
  end
  subgraph ns-obs["k8s namespace: unio-observability"]
    O[otel-collector] ; P[prometheus] ; GR[grafana] ; L[loki] ; TM[tempo] ; AL[alertmanager]
  end
  subgraph shared["shared infrastructure"]
    PG[(PostgreSQL)] ; R[(Redis)] ; MQ{{RabbitMQ}} ; V[(Vault)]
  end
```
Status: Docker Compose runs the Control plane (api, web, control-workers), the Runtime host (`runtime`, with its own migration job and DB role) and shared infra (PostgreSQL, Redis, RabbitMQ). Kubernetes namespaces/quotas/NetworkPolicies/Helm are **not yet written** (Phase 8).

## 4. Inter-plane communication

```mermaid
sequenceDiagram
  participant API as Control: unio-api
  participant DB as Control DB
  participant REL as Control: outbox relay
  participant MQ as RabbitMQ
  participant RT as Runtime: consumer
  participant RDB as Runtime DB (schema runtime)
  API->>DB: TX { aggregate change + outbox row }
  REL->>DB: poll unpublished (FOR UPDATE SKIP LOCKED)
  REL->>MQ: publish (confirmed, signed, correlation id, traceparent)
  REL->>DB: mark published
  MQ->>RT: deliver (quorum queue)
  RT->>RDB: TX { inbox dedupe + upsert config if version is newer }
  RT-->>MQ: ack   (poison/invalid signature → reject → DLQ; transient failure → redelivery up to limit → DLQ)
```

| Direction | Mechanism | Contract |
|---|---|---|
| Control → Runtime | RabbitMQ topic exchange `unio.control.events` | `mcp-server.config` v1 (**implemented**); agent config, tool assignment, policy, worker commands (planned) |
| Runtime → Control | RabbitMQ `unio.runtime.events` | worker registration, config acks, execution status (planned) |
| Any → Observability | Prometheus scrape; OTLP/HTTP | metrics from all three processes; request traces from unio-api |
| Synchronous management | REST (versioned `/api/v1`) | OpenAPI |
| UI real-time | polling today; Action Cable when needed | planned |
| Redis | cache + ephemeral coordination only, **never** the transport for critical events | — |

Reliability: outbox (producer), inbox/deduplication (consumer), idempotent version-guarded upserts, publisher confirms, DLQ with delivery limit, correlation ids + W3C trace context in every envelope, HMAC-signed bodies, message versioning in type + routing key.

## 5. Data ownership

```mermaid
flowchart LR
  subgraph Control["Control PostgreSQL — schema public (role unio_app)"]
    org[organisations, tenants, users, permissions] --- mcp[mcp_server] --- out[outbox_message]
  end
  subgraph Runtime["Runtime PostgreSQL — schema runtime (role unio_runtime)"]
    cfg[mcp_server_config — read model] --- inbox[inbox_message] --- exe[executions, checkpoints, workers — planned]
  end
  subgraph Obs["Observability stores"]
    prom[(Prometheus)] --- tempo[(Tempo)] --- loki[(Loki)]
  end
  out -. "RabbitMQ only; never shared tables" .-> cfg
```
`unio_runtime` has **no privileges** on control tables (verified by test). High-volume telemetry never goes to PostgreSQL. Retention/archival policies: planned with Phase 6.

## 6. Security boundaries (status)
- Runtime cannot touch control data: separate DB role + schema — **implemented & tested**.
- Messages are HMAC-SHA256 signed and verified; invalid ones go to the DLQ — **implemented & tested**.
- Broker per-plane credentials/ACLs, mTLS, workload identity, short-lived service tokens, Vault — **not yet** (documented; Phase 2/8).
- Runtime enforcing execution-time permissions: applies once tool execution exists (Phase 5); contract carries the policy data.

## 7. Resilience scenarios (10 required)

| # | Scenario | Design | Verified? |
|---|---|---|---|
| 1 | Control down during execution | Runtime serves from its own persisted config | ✅ test: runtime keeps config with Control stopped |
| 2 | Redis down | Cache fails open; Redis not in the config path | ✅ (Phase 1 test) |
| 3 | RabbitMQ down | Outbox accumulates; relay retries with backoff; drains on recovery | ✅ test: API returns 201 during outage, row sits in outbox, delivered after `start_app` |
| 4 | MCP server down | Gateway breaker/retry (Phase 3/5) | ❌ not built |
| 5 | Worker crash | Unacked messages are redelivered; inbox makes reprocessing idempotent | ◐ idempotency + retry/DLQ tested; an actual process kill mid-message is not |
| 6 | PostgreSQL blip | Consumer nack → redelivery → DLQ after 5 attempts; broker-facing services reconnect with backoff | ◐ persistent DB fault tested (revoked privilege → DLQ → recovery); a short connectivity loss is not |
| 7 | Observability down | Telemetry export is fire-and-forget; no execution dependency | ◐ by design, untested |
| 8 | Tenant quota exceeded | Runtime quota enforcement | ❌ not built |
| 9 | Agent loops on failing tool | Per-tool circuit breaker | ❌ not built |
| 10 | Bad config rollout | Versioned config; stale/duplicate ignored; invalid/unsigned/unsupported → DLQ, previous version stays active | ✅ tests |

## 8. Migration & implementation plan

| Increment | Scope | Status |
|---|---|---|
| **A** | This document, ADR-0008/0009, architecture tests for plane boundaries | ✅ done |
| **A** | `unio_contracts` (envelope + `mcp-server.config` v1), `unio_platform` (RabbitMQ topology/signing), Control outbox + relay, Runtime app (own schema/role, inbox, idempotent consumer, DLQ), compose service, container-backed tests | ✅ done |
| B | Runtime→Control acks (config version acknowledgement, worker registration), Control read-model of runtime state | ✅ done (6 container-backed tests). Execution status is not part of it: nothing executes yet |
| C | MCP Connection Gateway (STDIO + Streamable HTTP, IP pinning) + health probes and capability discovery | ✅ done |
| D | Tool Execution Engine with central policy enforcement; execution records + checkpoints in runtime schema | |
| E | Agent execution engine + provider abstraction; workflow engine (ADR-0006 spike) | |
| F | Observability plane completion: Alertmanager, dashboards, analytics, audit reporting; runtime metrics | |
| G | Frontend plane navigation + unified overview on real data; live updates | ◐ navigation + unified overview done (control/runtime health real; observability has no data source yet); live updates not done |
| H | Service-to-service auth, mTLS, Vault, K8s namespaces/quotas/NetworkPolicies, Helm, independent CI/CD pipelines | |

Backward compatibility: no existing API or table changed incompatibly. New: `mcp_server.config_version` (default 1, additive), `outbox_message` table, and the separate `runtime` schema.
