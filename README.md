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
| 🧭 | Admin UI organised by plane (Control · Runtime · Observability) with a unified health overview; unbuilt screens are clearly marked | ✅ |
| 🔀 | **Three-plane foundation** — two-way Control⇄Runtime channel (outbox, RabbitMQ, signed messages, idempotent inbox, dead-letter queues, config acknowledgements, worker registration); runtime keeps working if Control is down | ✅ |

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
git clone https://github.com/Code-Shandis/unio-mcp.git && cd unio-mcp
cp .env.example .env            # edit the passwords/keys
docker compose -f infrastructure/docker/docker-compose.yml --env-file .env up --build -d \
  postgres redis rabbitmq migrate migrate-runtime api control-workers runtime web
```

Open **http://localhost:5173** → click **Sign in** (development sign-in; a tenant ID is pre-filled).

| Service | URL |
|---|---|
| Web UI | http://localhost:5173 |
| API | http://localhost:8080 · OpenAPI at `/openapi/v1.json` · health at `/health/ready` · metrics at `/metrics` |
| Runtime host | http://localhost:8081 (`/health/ready`, `/metrics`) |
| PostgreSQL / Redis / RabbitMQ | `localhost:55432` / `56379` / `55672` (UI `55673`; change in `.env`) |

### Observability and logins

Start the monitoring stack too: `... up -d prometheus alertmanager grafana tempo loki otel-collector`. Every port is bound to `127.0.0.1` (this machine only).

| Service | URL | Username | Password |
|---|---|---|---|
| Web UI | http://localhost:5173 | none (dev sign-in button) | none |
| Grafana (dashboards) | http://localhost:3000 | `admin` | `GRAFANA_ADMIN_PASSWORD` in `.env` |
| RabbitMQ management | http://localhost:55673 | `RABBITMQ_USER` (default `unio`) | `RABBITMQ_PASSWORD` in `.env` |
| Prometheus (metrics, alert rules) | http://localhost:9090 | none | none |
| Alertmanager (active alerts) | http://localhost:9093 | none | none |
| PostgreSQL | `localhost:55432`, database `unio` | `unio_admin` (migrations), `unio_app` (Control), `unio_runtime` (Runtime) | `POSTGRES_ADMIN_PASSWORD`, `UNIO_APP_PASSWORD`, `UNIO_RUNTIME_PASSWORD` |
| Redis | `localhost:56379` | none | none |

Passwords are **never stored in the repository**. They come from your local `.env` (copied from `.env.example`, which holds `change-me-*` placeholders — replace them before exposing anything beyond your own machine). Prometheus and Alertmanager have no login because they are reachable only from `localhost`; put an authenticating reverse proxy in front before publishing those ports. Alertmanager does not send notifications yet, so alerts appear only in its UI.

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

UNIO is split into three planes with enforced boundaries — **Control** (decide, configure, govern), **Runtime** (execute) and **Observability** (monitor). The Control plane is a Clean Architecture modular monolith; the Runtime is a separate deployable with its own database schema and role, fed by signed, durable messages. Details: [three-plane architecture](docs/architecture/01-three-plane-architecture.md).

```mermaid
flowchart LR
  subgraph CP[Control plane]
    UI[React admin UI] --> API[unio-api<br/>REST · OpenAPI]
    API --> CDB[(PostgreSQL<br/>public schema · RLS)]
    API --> RD[(Redis cache<br/>fail-open)]
    CW[unio-control-workers<br/>outbox relay] --> CDB
  end
  subgraph RP[Runtime plane]
    RT[unio-runtime<br/>idempotent consumer] --> RDB[(PostgreSQL<br/>runtime schema · own role)]
  end
  CW -- "signed, versioned, durable" --> MQ{{RabbitMQ}} --> RT
  CP -. telemetry .-> OBS
  RP -. telemetry .-> OBS[Observability plane<br/>OTel · Prometheus · Grafana · Loki · Tempo]
```

More: [solution architecture](docs/architecture/00-solution-architecture.md) (diagrams, ERD, lifecycles, risks) and the [decision records](docs/architecture/adr/).

## Security model in one minute

1. **Tenant isolation, three layers** — the tenant id is read *only* from the validated token; every query is filtered by EF; PostgreSQL RLS enforces it again under a non-superuser role.
2. **SSRF guard** — user-supplied endpoints must resolve to public addresses.
3. **Credentials are references** — a server's credential is entered as `env:NAME` or `file:NAME`; the secret itself lives only in the runtime (per tenant) and is sent over https only. Pasting a real token is rejected.
4. **STDIO is opt-in** — running local MCP servers executes programs on the runtime host, so it is off by default, restricted to an allow-list, started without a shell and with a scrubbed environment. Read [ADR-0010](docs/architecture/adr/0010-credentials-and-stdio-gateway.md) before enabling it.
5. **No secrets in the repo** — `.env` is git-ignored; production secrets belong in a vault.
6. Found a vulnerability? Please follow [SECURITY.md](SECURITY.md).

## Project layout

```
src/backend        Control: Domain · Application · Infrastructure · Api · Workers   |   Runtime: Runtime · Runtime.Host
                   Boundary: Contracts · Messaging · Shared                          (.NET 10)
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
dotnet test UNIO.Planes.Tests        # PostgreSQL + Redis + RabbitMQ: inter-plane flow, DLQ, outages
cd ../src/frontend/unio-web && npm test
```

## Contributing

Contributions are very welcome! Start with [CONTRIBUTING.md](CONTRIBUTING.md) and the open items in [`docs/CHECKLIST.md`](docs/CHECKLIST.md).
Please follow our [Code of Conduct](CODE_OF_CONDUCT.md).

## License

[Apache License 2.0](LICENSE) © The UNIO MCP contributors.
