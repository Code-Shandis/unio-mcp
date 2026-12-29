# UNIO MCP — Solution Architecture

> Status: living document. Every claim of "implemented" is tracked in [`../CHECKLIST.md`](../CHECKLIST.md) and is only ticked once verified.

## 1. High-level architecture

```mermaid
flowchart LR
  subgraph Clients
    WEB[React SPA<br/>unio-web]
    API_CLIENT[API / CLI clients]
    AGENT[External agents<br/>API-key / OAuth client creds]
  end
  subgraph Edge
    NGINX[NGINX Ingress<br/>TLS, WAF rules, rate limit]
  end
  subgraph UNIO["UNIO (Ruby on Rails 8.1)"]
    API[unio-api<br/>REST]
    WRK[unio-control-workers + unio-runtime<br/>outbox, retention,<br/>health probes]
  end
  subgraph Data
    PG[(PostgreSQL 17<br/>RLS, JSONB, partitions)]
    REDIS[(Redis<br/>cache, locks, pub/sub)]
    VAULT[(Secrets vault<br/>Vault / KMS)]
  end
  subgraph MCP["MCP estate"]
    REMOTE[Remote MCP servers<br/>Streamable HTTP]
    LOCAL[Supervised MCP processes<br/>STDIO, sandboxed]
  end
  subgraph Obs["Observability"]
    OTEL[OTel Collector] --> PROM[Prometheus] --> GRAF[Grafana]
    OTEL --> LOKI[Loki]
    OTEL --> TEMPO[Tempo]
  end
  WEB --> NGINX --> API
  API_CLIENT --> NGINX
  AGENT --> NGINX
  API --- PG
  API --- REDIS
  WRK --- PG
  WRK --- REDIS
  API --- VAULT
  WRK --> REMOTE
  WRK --> LOCAL
  API --> OTEL
  WRK --> OTEL
```

## 2. Layers inside each Rails application (dependency rule: arrows point inward)

```mermaid
flowchart TB
  WEB[app/controllers · bin/*<br/>delivery] --> UC
  AD[app/adapters<br/>ActiveRecord, Redis, RabbitMQ, MCP, JWT<br/>Container = composition root] --> UC
  WEB --> AD
  UC[app/use_cases<br/>one class per use case, input validation] --> DOM
  DOM[app/domain<br/>aggregates, value objects, rules · plain Ruby]
  AD --> MODELS[app/models<br/>ActiveRecord mappings only]
```

Each layer is its own namespace (`Domain`, `UseCases`, `Adapters`). Use cases receive their collaborators (repository, cache, egress guard, clock) as arguments and return a `Domain::Result`; only `Adapters::Container` knows the implementations. Enforced by `control/test/architecture`.

## 3. Module boundaries (modular monolith)

| Module | Owns | Publishes events | Extraction candidate? |
|---|---|---|---|
| Identity & Tenancy | Organisation, Tenant, User, Role, Permission, ApiCredential | `UserInvited`, `CredentialRotated` | No |
| Security & Audit | AuditEvent, SecretReference, policies | — (consumes all) | Audit sink — yes (volume) |
| MCP Registry | McpServer, config, versions, tools/resources/prompts, health | `McpServerRegistered`, `ToolsDiscovered`, `McpServerHealthChanged` | Health prober — yes |
| Agents | Agent, versions, capabilities, assignments, tool permissions | `AgentPublished`, `AgentDisabled` | No |
| Orchestration | Workflow, versions, executions, traces | `ExecutionStarted/Completed/Failed` | Executor workers — yes |
| Monitoring | alerts, notifications, dashboards | `AlertRaised` | No |
| Integrations | webhooks, external connectors | — | No |

Modules communicate through use-case interfaces and domain/integration events (transactional outbox) — never through each other's tables.

## 4. Component interaction — tool invocation (the "authorised execution gateway")

```mermaid
sequenceDiagram
  participant A as Agent run
  participant GW as ToolExecutionGateway
  participant POL as PolicyEngine (RBAC+ABAC)
  participant SSRF as EgressGuard
  participant MCP as MCP client (transport adapter)
  participant AUD as Audit + Telemetry
  A->>GW: InvokeTool(agent, tool, args)
  GW->>POL: authorise(tenant, agent, tool, args)
  POL-->>GW: allow / deny (+reason)
  GW->>GW: validate args vs stored JSON Schema
  GW->>SSRF: resolve + check target
  GW->>MCP: tools/call (timeout, retry, breaker)
  MCP-->>GW: result / error
  GW->>AUD: ToolExecution row, audit event, span, metrics
  GW-->>A: result (size-capped, tagged untrusted)
```

Tool results are treated as **untrusted data** (prompt-injection posture): size-capped, marked, never interpreted as instructions by the platform.

## 5. Database ERD (core)

```mermaid
erDiagram
  ORGANISATION ||--o{ TENANT : has
  TENANT ||--o{ USER_ACCOUNT : has
  TENANT ||--o{ ROLE : defines
  USER_ACCOUNT ||--o{ USER_ROLE : assigned
  ROLE ||--o{ USER_ROLE : grants
  ROLE ||--o{ ROLE_PERMISSION : includes
  TENANT ||--o{ MCP_SERVER : owns
  MCP_SERVER ||--o{ MCP_SERVER_VERSION : versions
  MCP_SERVER ||--o{ MCP_SERVER_HEALTH : probes
  MCP_SERVER ||--o{ MCP_TOOL : exposes
  MCP_SERVER ||--o{ MCP_RESOURCE : exposes
  MCP_SERVER ||--o{ MCP_PROMPT : exposes
  TENANT ||--o{ AGENT : owns
  AGENT ||--o{ AGENT_VERSION : versions
  AGENT ||--o{ AGENT_MCP_SERVER : uses
  MCP_SERVER ||--o{ AGENT_MCP_SERVER : assigned
  AGENT ||--o{ AGENT_TOOL_PERMISSION : granted
  MCP_TOOL ||--o{ AGENT_TOOL_PERMISSION : target
  TENANT ||--o{ WORKFLOW : owns
  WORKFLOW ||--o{ WORKFLOW_VERSION : versions
  WORKFLOW_VERSION ||--o{ WORKFLOW_EXECUTION : runs
  WORKFLOW_EXECUTION ||--o{ AGENT_EXECUTION : spawns
  AGENT_EXECUTION ||--o{ TOOL_EXECUTION : invokes
  AGENT_EXECUTION ||--o{ EXECUTION_LOG : logs
  TENANT ||--o{ AUDIT_EVENT : records
  TENANT ||--o{ API_CREDENTIAL : issues
  TENANT ||--o{ SECRET_REFERENCE : stores
```

Cross-cutting columns on every tenant-owned table: `id uuid`, `tenant_id uuid NOT NULL`, `created_at`, `updated_at`, `xmin`-based concurrency token, `deleted_at` (soft delete where it matters). High-volume tables (`tool_execution`, `execution_log`, `audit_event`, `mcp_server_health`) are range-partitioned by month on `created_at`. RLS: `USING (tenant_id = current_setting('app.tenant_id')::uuid)`; the API sets `app.tenant_id` per connection/transaction.

## 6. MCP server lifecycle

```mermaid
stateDiagram-v2
  [*] --> Draft
  Draft --> Registered: validate config + egress policy
  Registered --> Connecting: probe / start
  Connecting --> Ready: initialize + capabilities negotiated
  Connecting --> Degraded: retry budget in use
  Degraded --> Ready: probe ok
  Degraded --> Unreachable: breaker open
  Ready --> Degraded: probe fail
  Unreachable --> Connecting: backoff elapsed
  Ready --> Disabled: admin disable
  Disabled --> Registered: admin enable
  Registered --> Retired: soft delete
  Ready --> Retired
```

*Managed* (STDIO, platform-supervised) servers additionally support Start/Stop/Restart. *Remote* (HTTP) endpoints are **observe-only**: the platform never offers start/stop for them. The distinction is a first-class `HostingMode` value (`Remote` | `Supervised`) and the domain rejects lifecycle commands on `Remote`.

## 7. Agent lifecycle

```mermaid
stateDiagram-v2
  [*] --> Draft
  Draft --> Published: publish version (immutable snapshot)
  Published --> Published: new version published
  Published --> Disabled: disable
  Disabled --> Published: enable
  Published --> Archived
  Disabled --> Archived
```

Agent versions are immutable snapshots of instructions, model config, MCP assignments and tool permissions; executions pin a version.

## 8. Agent ↔ MCP interaction

Agents never talk to MCP servers directly. A run asks the **ToolExecutionGateway** (see §4), which owns pooled MCP client sessions per (tenant, server), applies the per-agent allow-list, rate limits (Redis), circuit breaker, timeouts and audit. Model providers sit behind `IModelProvider` so no vendor is hard-wired.

## 9. Security architecture

- **AuthN**: OIDC/OAuth 2.1 (authorization code + PKCE) for humans; JWT bearer validation; hashed, prefix-identified API keys and client-credentials for services.
- **AuthZ** (planned): RBAC permissions (`mcp.servers.read`, …) checked in use cases + ABAC conditions (environment, tags, IP) in the policy engine.
- **Tenancy**: tenant resolved from token claim only (never from request body); an explicit tenant filter in every repository **and** PostgreSQL RLS (defence in depth).
- **Secrets**: only `SecretReference` rows (vault path + version) are stored; values live in the vault. Credentials hashed (API keys: SHA-256 of high-entropy key; passwords delegated to the IdP).
- **SSRF**: `EgressGuard` resolves DNS, blocks loopback/link-local/private/metadata ranges unless tenant allow-listed, pins the resolved IP for the connection (anti DNS-rebinding), enforces scheme/port allow-lists and redirect limits.
- **STDIO isolation**: supervised processes run in a locked-down container/sandbox (no network by default, read-only FS, CPU/mem limits, non-root). Not implemented in-process on the API host.
- **Audit**: append-only `audit_event`, hash-chained per tenant for tamper evidence.

## 10. Infrastructure & deployment

Local: Docker Compose (api, control-workers, runtime, web, postgres, redis, otel-collector, prometheus, grafana, loki, tempo). Prod: Kubernetes + Helm, NGINX ingress, HPA on API, separate worker Deployment, managed PostgreSQL/Redis recommended, Vault via CSI/External Secrets, Terraform for cloud primitives, GitHub Actions for build/test/scan/deploy with rolling updates and `helm rollback`.

## 11. Repository structure

See repo root; matches the layout in the master prompt (`src/backend/{control,runtime,gems}`, `src/frontend/unio-web`, `tests/planes`, `infrastructure/*`, `docs/*`).

## 12. Implementation roadmap

Eight phases as defined in the master prompt; progress and acceptance criteria in [`../CHECKLIST.md`](../CHECKLIST.md). A phase is closed only when its acceptance criteria are verified by automated tests or a recorded manual run.

## 13. Technical risk assessment

| # | Risk | Impact | Mitigation |
|---|---|---|---|
| R1 | Scope: whole platform is a multi-team, multi-quarter effort | Schedule | Vertical slices per phase; every phase leaves the app runnable; explicit checklist |
| R2 | MCP spec churn (transports/auth evolving) | Rework | Isolate behind `IMcpTransport` adapters; a small client of our own for the probed subset (ADR-0011), tested against the official Ruby SDK; record negotiated version |
| R3 | SSRF via user-configured endpoints | Critical | `EgressGuard`, IP pinning, allow-lists, network policies; security tests |
| R4 | STDIO servers = arbitrary code execution | Critical | Supervised mode off by default; sandboxed container runner; never in API process |
| R5 | Cross-tenant leakage | Critical | Tenant claim only, repository filters + Postgres RLS, architecture & integration tests with two tenants |
| R6 | Prompt injection through tool output | High | Untrusted-data tagging, per-agent allow-lists, size/shape caps, approval policies for sensitive tools |
| R7 | Telemetry volume overwhelms Postgres | Medium | Monthly partitions, retention jobs, aggregate rollups; ship raw logs/traces to Loki/Tempo |
| R8 | Redis outage | Medium | Cache-aside with fail-open reads; Redis never a source of truth; locks fall back to PG advisory locks |
| R9 | Durable workflows hand-rolled badly | High | Persist state machine + outbox in PG with lease-based workers; evaluate Temporal/Elsa before Phase 5 (ADR pending) |
| R10 | Claimed performance not validated | Medium | k6 suites; targets set from measured baselines (Phase 8), none asserted now |
