# UNIO MCP — Living Implementation Checklist

Legend: `[x]` implemented **and verified** (evidence noted) · `[~]` in progress / partially done · `[ ]` outstanding

## Backend migration from .NET to Ruby on Rails (ADR-0011, 2026-12-29)
- [x] Control and Runtime rewritten as two Rails 8.1 apps plus `unio_contracts` / `unio_platform`; .NET code removed; React UI unchanged apart from one code comment
- [x] `scripts/test.sh`: gem, Control, Runtime and cross-plane tests against real PostgreSQL, Redis and RabbitMQ; RuboCop, Brakeman and bundler-audit clean
- [x] Frontend lint, typecheck, 24 tests and build pass
- [x] Database adoption: both sets of Rails migrations applied over a schema created by the old EF scripts, with an existing row read back identically
- [x] API parity spot-check: the same request sequence against the old `unio/api` image and the new one (about 30 calls, not exhaustive); differences are listed in ADR-0011 or were fixed
- [x] Compose stack built from the new Dockerfiles: all containers healthy (read-only filesystem, no capabilities), Prometheus targets up; UI walked through in a browser (sign in, register, SSRF block, validation, disable/enable, capabilities dialog, runtime overview, delete)
- [~] CI workflow updated; not yet executed on GitHub
- [ ] Not re-verified since the migration: Grafana panels, alert delivery, traces arriving in Tempo (export from the API verified against a stub collector only), logs in Loki
- [ ] No load or performance comparison with the .NET implementation

## Phase 1 — Architecture & Foundation
- [x] Architecture doc, diagrams (system, layers, sequence, ERD, lifecycles), risk assessment — `docs/architecture/00-solution-architecture.md`
- [x] ADRs 0001–0011 (0006 durable-workflow engine is *Proposed*, decided in Phase 5)
- [x] Layered backend (domain ← use cases ← adapters/controllers) with architecture tests for the dependency rule and plane boundary
- [x] Domain: `McpServer` aggregate with Remote-vs-Supervised rules
- [x] Use cases with injected ports: register/get/list/enable/disable/delete
- [x] PostgreSQL: snake_case schema, JSONB, `xmin` concurrency, soft delete, partial unique index, idempotent migrations
- [x] Tenant isolation: JWT `tid` claim only + repository filter + forced RLS under a non-superuser role (tests include raw access without a tenant and cross-tenant API calls)
- [x] Redis cache-aside, fail-open (tested against an unreachable Redis)
- [x] SSRF egress guard at registration, and address pinning at connection time in the runtime
- [x] API: Problem Details, correlation IDs, rate limiting, request size limit, OpenAPI, health (live/ready), Prometheus `/metrics`, OpenTelemetry request tracing
- [x] React shell (Vite, TS, MUI, TanStack Query, Zustand, Router, RHF, Zod): all nav areas; Overview + MCP Servers wired to the real API; unbuilt areas say so
- [ ] Playwright E2E specs (dependency installed, no specs yet)
- [ ] Code-coverage measurement against the 80% target

### Known gaps / honest caveats
- Sign-in is a **development-only** `/dev/token` endpoint; real OIDC/RBAC is Phase 2. No endpoint has permission checks beyond "has a tenant".
- No audit trail yet (Phase 2); tool execution and supervised processes are not built — "Ready/Degraded" registration statuses exist in the model but nothing sets them.
- Rate limiting is per API process; Redis-coordinated limits, cache-stampede protection and idempotency keys: not yet.
- No live push to the UI (it polls).
- Runtime and control workers emit no traces.

## Three-plane architecture (docs/fundamentals/layers.md) — increment A

_Entries below were recorded while the backend was .NET; test counts and "verified" notes refer to that implementation unless the migration section above covers them._
- [x] Plan, diagrams, gap/violation analysis, ADR-0008/0009 — `docs/architecture/01-three-plane-architecture.md`
- [x] Code boundary: separate `control` and `runtime` applications sharing only the two gems; architecture tests enforce Runtime↛Control and Control↛Runtime
- [x] Data boundary: separate `runtime` schema + `unio_runtime` role with **no** privileges on control tables (tested via SQL; also checked in the compose stack)
- [x] Control outbox (same-transaction), relay in `unio-control-workers`, publisher confirms, RabbitMQ topology (quorum queue, delivery limit, DLQ)
- [x] Runtime inbox + version-guarded idempotent consumer; HMAC-signed, versioned envelopes
- [x] 7 container-backed tests (PostgreSQL + Redis + RabbitMQ): flow, role isolation, duplicate/stale, bad-signature/unsupported → DLQ, retry → DLQ → recovery, broker outage, control-plane-down
- [x] Compose: rabbitmq, migrate-runtime, control-workers, runtime (own image, own DB role); verified end-to-end across containers, including Control stopped and Runtime stopped
- [x] Frontend: navigation grouped into the three planes (all spec entries); Unified Overview with real Control/Runtime health and drill-down; Observability shown as "no data source" (15 frontend tests)
- [x] Container images: Control (API, workers, migrations) and Runtime
- [x] Runtime→Control channel (increment B): runtime outbox (ack written in the same transaction as the config upsert) + relay; signed worker-status heartbeats every 10 s; Control consumer with inbox dedupe, version-guarded upsert, tenant-scoped RLS table (`runtime_server_state`) and platform-level `runtime_worker`; control DLQ; API `GET /api/v1/runtime/status` and `/runtime/servers`; Runtime Overview screen on real data. 6 new container-backed tests (ack convergence, worker registration, tenant isolation API+RLS, runtime outage → Pending → InSync, Control consumer down → acks wait in broker → delivered, stale/duplicate/untrusted acks)
- [x] Startup re-acknowledgement (`ReacknowledgeConfigs`): found in the real stack when servers applied before acks existed stayed Pending; now heals lost acks too. Verified: 6/6 servers InSync after runtime restart, both DLQs empty
- [ ] Runtime→Control still missing: execution status/results (no executions exist yet); worker list/detail screen; alerting on stale workers or long-Pending servers
- [x] MCP Connection Gateway, first slice (increment C): SSRF `EndpointGuard` (private/loopback/link-local/metadata/CGNAT/IPv6 ULA, mixed DNS answers, resolve-once + socket pinning, no redirects, `GATEWAY_ALLOW_PRIVATE_NETWORKS` off by default); `Prober` with the gateway's own MCP client (initialize + list tools); `HealthProbeWorker` writes `runtime.mcp_server_health` every 30 s
- [x] Health Runtime→Control: signed `mcp-server.health` via the runtime outbox (on change + 5-min heartbeat), Control table `runtime_server_health` (RLS, latest-probe-wins), `health` fields on `GET /api/v1/runtime/servers` (`unknown` = never reported, `stale` = no report for 15 min), Health column on the MCP Servers registry and the Runtime Overview. Tests: guard (17), real in-process MCP server probe, worker→DB, runtime→Control flow, tenant isolation + out-of-order reports, UI (3)
- [x] Phase 3 discovery: the prober negotiates the protocol and discovers tools, resources and prompts (resources/prompts only if the server declares the capability; failures there never fail the probe); lists capped at 200 items, text truncated. Stored in `runtime.mcp_server_catalog`, sent as signed `mcp-server.catalog` only on change or hourly, kept across failed probes; Control `runtime_server_catalog` (RLS, latest-wins, oversize rejected); `GET /api/v1/runtime/servers/{id}/catalog`; "Capabilities" dialog in the MCP Servers registry. Tests: real in-process MCP server with tools+resources+prompts, worker dedupe (one message for an unchanged catalog), Control flow with tenant isolation / out-of-order / oversize (4 backend), UI (2). **Not yet verified in the compose stack**
- [x] Credential injection + STDIO transport (ADR-0010): `CredentialSecretRef` is validated as an `env:`/`file:` reference (a pasted secret value is rejected), resolved only inside the runtime with per-tenant namespacing, sent as a bearer token over https only; 401/403 → `unauthorized`, unresolvable → `credential_error`. STDIO is off by default, command allow-list, no shell, scrubbed child environment (verified against a real child process), probe-only lifetime, probed every 5 min. Registration form supports transport, command, arguments and credential reference. Tests: resolver (isolation, traversal, malformed), protected HTTP server (right/wrong/missing credential, plain-http refusal), Control validation, STDIO (disabled/allowlist/real server/non-startable/environment), UI (2). **Not yet verified in the compose stack; the runtime image has no MCP server binaries, so STDIO there needs a custom image**
- [ ] Gateway still missing: long-lived supervised processes and tool execution (execution workers), tool/agent/workflow engines (D–E), vault-backed secret provider
- [x] Observability stack started and verified in compose: OTel collector, Prometheus (scrapes api + runtime, both `up`), Tempo (holds traces from unio-api), Loki (ready after ~3 min warm-up), Grafana (datasources with fixed UIDs + provisioned dashboard `UNIO — Control & Runtime planes`; panel queries return data for both planes)
- [~] Domain metrics + alerting (F): outbox backlog and oldest-message-age gauges on both planes, control-workers now exposes `/metrics` (:8082), RabbitMQ per-queue DLQ depth scraped from its built-in exporter, 8 Prometheus alert rules (`monitoring/alerts.yml`: target down, outbox backlog warn/critical, runtime backlog, DLQ non-empty, signature failures, transient errors, unhealthy servers) and Alertmanager in compose; 6 new dashboard panels. Verified: rules pass `promtool check rules`, Alertmanager config passes `amtool`, gauge/sampler tests (2). **Not yet verified in the running stack. Alertmanager has no delivery receiver (alerts show in its UI only)**
- [ ] Observability plane remaining: a real notification receiver, log ingestion verified end-to-end into Loki, analytics, audit reporting, UI screens backed by these (F)
- [ ] Service-to-service auth, mTLS, per-plane broker credentials/ACLs, Vault + key rotation (H)
- [ ] Kubernetes namespaces/quotas/NetworkPolicies, Helm, independent CI/CD per plane (H)
- [x] Retention on both planes (hourly, `RETENTION_*` settings): published outbox rows 7 d, inbox dedupe rows 14 d, stale `runtime_worker` rows 24 h; unpublished outbox rows are never deleted; counter `unio_*_retention_pruned_total`. Tests run as the real `unio_app` / `unio_runtime` roles (2). The Control migration grants DELETE only where needed. **Not yet verified in the compose stack**
- [ ] DLQ inspection/replay tooling, live UI updates, tenant quotas, circuit breakers
- [ ] Resilience scenarios 4, 8, 9 not built; 5, 6, 7 only partially covered (see plan doc table)

## Phase 2 — Identity & Security: outstanding
## Phase 3 — MCP Management: outstanding
## Phase 4 — Agent Management: outstanding
## Phase 5 — Orchestration: outstanding
## Phase 6 — Monitoring & Observability: outstanding
## Phase 7 — Enterprise Frontend: outstanding (shell + 2 screens done)
## Phase 8 — Production Readiness: outstanding
