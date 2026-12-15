<div align="center">

# UNIO MCP

**One Platform. All Agents. Unified Control.**

An open-source control plane for managing, governing and observing your **Model Context Protocol (MCP)** servers and AI agents.

[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-7-DC382D?logo=redis&logoColor=white)
![Status](https://img.shields.io/badge/status-early%20development-orange)
[![PRs welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](CONTRIBUTING.md)

<img src="docs/images/mcp-servers.png" alt="UNIO MCP server registry" width="900">

</div>

> **Early development.** Phase 1 (foundation) is complete and verified; later phases are planned.
> [`docs/CHECKLIST.md`](docs/CHECKLIST.md) lists exactly what works today and what doesn't — we never tick a box that isn't verified.

---

## Why UNIO?

Teams adopting AI agents end up with dozens of MCP servers, scattered credentials, and no answer to *"which agent can call which tool, and who approved it?"*
UNIO is the single place to register servers, control access, and see what is happening — built secure-by-default for multi-tenant organisations.

## What works today (Phase 1)

| | Capability | Status |
|---|---|---|
| 🗂️ | **MCP server registry** — register, search, filter, sort, page, enable/disable, delete | ✅ |
| 🏢 | **Multi-tenancy** — tenant from the token only; EF filter **and** PostgreSQL Row-Level Security | ✅ |
| 🛡️ | **SSRF protection** — private, loopback and cloud-metadata targets are blocked | ✅ |
| ⚡ | **Redis cache** that fails open (Redis down ⇒ API keeps working) | ✅ |
| 📈 | Health checks, Prometheus metrics, OpenTelemetry wiring, structured logs, correlation IDs | ✅ |
| 🧭 | Admin UI shell with all 15 areas (2 live, the rest clearly marked as planned) | ✅ |

**Coming next:** OIDC sign-in & RBAC (Phase 2) · MCP protocol, tool discovery & health probing (Phase 3) · agents (Phase 4) · durable orchestration (Phase 5) · dashboards & alerting (Phase 6).

## Screenshots

<table>
  <tr>
    <td width="50%"><img src="docs/images/overview.png" alt="Overview dashboard"><br><sub><b>Overview</b> — live counts and platform readiness</sub></td>
    <td width="50%"><img src="docs/images/ssrf-blocked.png" alt="SSRF protection"><br><sub><b>Secure by default</b> — metadata address rejected by the egress guard</sub></td>
  </tr>
</table>

## Quick start

You need **Docker** only (to run it) — plus **.NET 10 SDK** and **Node 24** (to develop).

```bash
git clone <your-fork-url> unio-mcp && cd unio-mcp
cp .env.example .env            # edit the passwords/keys
docker compose -f infrastructure/docker/docker-compose.yml --env-file .env up --build -d \
  postgres redis migrate api web
```

Open **http://localhost:5173** → click **Sign in** (development sign-in; a tenant ID is pre-filled).

| Service | URL |
|---|---|
| Web UI | http://localhost:5173 |
| API | http://localhost:8080 · OpenAPI at `/openapi/v1.json` · health at `/health/ready` · metrics at `/metrics` |
| PostgreSQL / Redis | `localhost:55432` / `localhost:56379` (change in `.env`) |

> 💡 When registering a server, use a **public** URL. Private/loopback addresses are blocked on purpose (see [SECURITY.md](SECURITY.md)).
> To allow in-cluster hosts, add them to `Egress:AllowedHosts`.

Stop with `docker compose -f infrastructure/docker/docker-compose.yml --env-file .env stop`.

<details>
<summary><b>Run from source (hot reload)</b></summary>

```bash
docker compose -f infrastructure/docker/docker-compose.yml --env-file .env up -d postgres redis
cd src/backend
dotnet run --project UNIO.Api -- --migrate                    # applies migrations (admin connection)
dotnet run --project UNIO.Api --urls http://localhost:8080
cd ../frontend/unio-web && npm install && npm run dev          # http://localhost:5173
```
</details>

## Architecture

A **modular monolith** following Clean Architecture; modules can be extracted later if scale demands it.

```mermaid
flowchart LR
  UI[React admin UI] --> API[UNIO.Api<br/>REST · OpenAPI]
  API --> APP[Application<br/>CQRS · validation]
  APP --> DOM[Domain<br/>aggregates · rules]
  API --> INF[Infrastructure]
  INF --> PG[(PostgreSQL<br/>RLS · JSONB)]
  INF --> RD[(Redis<br/>cache, fail-open)]
  INF -. "SSRF-guarded" .-> MCP[Your MCP servers]
  WRK[UNIO.Workers] --> PG
  API --> OBS[OpenTelemetry → Prometheus · Grafana · Loki · Tempo]
```

More: [solution architecture](docs/architecture/00-solution-architecture.md) (diagrams, ERD, lifecycles, risks) and the [decision records](docs/architecture/adr/).

## Security model in one minute

1. **Tenant isolation, three layers** — the tenant id is read *only* from the validated token; every query is filtered by EF; PostgreSQL RLS enforces it again under a non-superuser role.
2. **SSRF guard** — user-supplied endpoints must resolve to public addresses.
3. **No secrets in the repo** — `.env` is git-ignored; production secrets belong in a vault.
4. Found a vulnerability? Please follow [SECURITY.md](SECURITY.md).

## Project layout

```
src/backend        Domain · Application · Infrastructure · Api · Workers · Shared   (.NET 10)
src/frontend       unio-web   (React, TypeScript, Vite, MUI, TanStack Query, Zustand)
tests              unit · architecture · container-backed API integration tests
infrastructure     docker · monitoring configs   (kubernetes, helm, terraform: planned)
docs               architecture, ADRs, checklist, screenshots
```

## Testing

```bash
cd tests
dotnet test UNIO.Domain.Tests        # also: Application, Infrastructure, Architecture
dotnet test UNIO.Api.Tests           # real PostgreSQL + Redis via Testcontainers (needs Docker)
cd ../src/frontend/unio-web && npm test
```

## Contributing

Contributions are very welcome! Start with [CONTRIBUTING.md](CONTRIBUTING.md) and the open items in [`docs/CHECKLIST.md`](docs/CHECKLIST.md).
Please follow our [Code of Conduct](CODE_OF_CONDUCT.md).

## License

[Apache License 2.0](LICENSE) © The UNIO MCP contributors.
