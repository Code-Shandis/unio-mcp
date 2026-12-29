# Security Policy

UNIO MCP is infrastructure that holds credentials and brokers tool access for AI agents, so we take security reports seriously.

## Reporting a vulnerability
**Do not open a public issue.** Use GitHub's private vulnerability reporting ("Security" tab → "Report a vulnerability").
Include affected version/commit, reproduction steps, and impact. We aim to acknowledge within 3 working days and to
provide a fix or mitigation plan within 30 days, crediting reporters who want credit.

## Supported versions
The project is pre-1.0 (Phase 1 foundation). Only the `main` branch receives security fixes.

## Scope notes
Known, documented limitations are tracked in [`docs/CHECKLIST.md`](docs/CHECKLIST.md) (for example: development-only sign-in,
no real user sign-in yet). Reports about those are welcome but are already on the roadmap.
High-value areas: tenant isolation (repository filters + PostgreSQL RLS), the SSRF egress guard, authentication, secret handling.

## Hardening defaults you should not weaken
- Runtime database role must be `NOSUPERUSER NOBYPASSRLS`.
- `EGRESS_ALLOW_PRIVATE_NETWORKS` and `GATEWAY_ALLOW_PRIVATE_NETWORKS` must be `false` outside local development.
- `/dev/token` answers only when `UNIO_ENVIRONMENT=Development`; leave it unset in any shared deployment.
- A signing key starting with `dev-` is refused outside Development and Testing.
