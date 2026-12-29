# Changelog
All notable changes are documented here. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versioning: [SemVer](https://semver.org/).

## [Unreleased]
### Changed
- **Backend rewritten from .NET 10 to Ruby on Rails 8.1** (Ruby 4.0): two applications (Control and Runtime) and two shared gems. The React UI, HTTP API, message contracts, database schema, roles and ports are unchanged, and existing databases are adopted in place (ADR-0011).
- In-container configuration moved to plain environment variables (see README "Configuration"). `/dev/token` is enabled by `UNIO_ENVIRONMENT=Development`.
- The official .NET MCP SDK is replaced by a small client in the runtime gateway, tested against the official Ruby SDK.
- Enum query filters are now case-insensitive; API traces are exported over OTLP/HTTP (port 4318).

### Removed
- The .NET solution and its test projects. There is no development fallback configuration: all settings come from the environment.
### Added
- Phase 1 foundation: Clean Architecture backend (.NET 10), MCP server registry slice, tenant isolation (JWT claim + EF filter + PostgreSQL RLS), Redis fail-open cache, SSRF egress guard, Problem Details, health/metrics, React admin shell, Docker Compose stack, CI workflow, ADRs.
