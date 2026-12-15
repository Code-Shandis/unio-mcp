# UNIO MCP — Living Implementation Checklist

Legend: `[x]` implemented **and verified** (evidence noted) · `[~]` in progress / partially done · `[ ]` outstanding

## Phase 1 — Architecture & Foundation
- [x] Architecture doc, diagrams (system, Clean Arch, sequence, ERD, lifecycles), risk assessment — `docs/architecture/00-solution-architecture.md`
- [x] ADRs 0001–0007 (0006 durable-workflow engine is *Proposed*, decided in Phase 5)
- [x] Backend solution + Clean Architecture projects; warnings-as-errors; vulnerable-package pins (build clean)
- [x] Architecture tests enforcing the dependency rule (5 tests passing)
- [x] Domain: tenant-owned aggregate base types; `McpServer` aggregate with Remote-vs-Supervised rules (15 domain tests)
- [x] Application: in-house CQRS dispatcher + FluentValidation; register/get/list/enable/disable/delete use cases (9 tests)
- [x] EF Core + PostgreSQL: snake_case schema, JSONB, `xmin` concurrency, soft delete, partial unique index, initial migration
- [x] Tenant isolation: JWT `tid` claim only + EF filter + PostgreSQL RLS under non-superuser role (verified with raw SQL as runtime role, cross-tenant API tests)
- [x] Redis cache-aside, fail-open (verified by stopping the Redis container mid-test)
- [x] SSRF egress guard at registration (24 unit tests + API tests for metadata/loopback/private targets)
- [x] API: Problem Details, correlation IDs, rate limiting, OpenAPI, health (live/ready), Prometheus `/metrics`, Serilog, OpenTelemetry wiring (14 container-backed integration tests passing)
- [x] React shell (Vite, TS, MUI, TanStack Query, Zustand, Router, RHF, Zod): all 15 nav areas; Overview + MCP Servers wired to the real API; unbuilt areas say so (typecheck, build, 10 component/client tests passing)
- [x] Docker Compose core stack (postgres, redis, migrate, api, web, non-root/read-only/cap-drop): verified end-to-end through the nginx proxy — token, register, list, cross-tenant isolation, SSRF block, 401, readiness, all containers healthy. Observability containers not yet started (see below)
- [~] CI workflow written (`.github/workflows/ci.yml`); not yet executed on GitHub
- [ ] Playwright E2E (dependency installed, no specs yet)
- [ ] OTel Collector/Prometheus/Grafana/Loki/Tempo configs are written but **unverified** (not started in compose run yet)
- [ ] `UNIO.E2E.Tests`, code-coverage measurement against the 80% target

### Known gaps / honest caveats (Phase 1)
- Sign-in is a **development-only** `/dev/token` endpoint; real OIDC/RBAC is Phase 2. No endpoint has permission checks beyond "has a tenant".
- No audit trail yet (Phase 2); MCP protocol, discovery, health probing and supervised processes are Phase 3 — "Ready/Degraded" statuses exist in the model but nothing sets them yet.
- SSRF guard validates at registration only; connect-time IP pinning is mandatory in Phase 3 (ADR-0005).
- Redis-coordinated rate limiting, cache-stampede protection, idempotency keys: not yet.
- SignalR hub not yet added (first needed with health streaming, Phase 3/6).
- `Workers` host only emits a heartbeat; no real jobs yet.

## Phase 2 — Identity & Security: outstanding
## Phase 3 — MCP Management: outstanding
## Phase 4 — Agent Management: outstanding
## Phase 5 — Orchestration: outstanding
## Phase 6 — Monitoring & Observability: outstanding
## Phase 7 — Enterprise Frontend: outstanding (shell + 2 screens done)
## Phase 8 — Production Readiness: outstanding
