# ADR-0011: Backend in Ruby on Rails

- Status: Accepted
- Date: 2026-12-29
- Supersedes: ADR-0002. Updates implementation details of ADR-0001, 0003–0005 and 0007–0010; their decisions stand.

## Context
The backend was written in .NET 10. The project owner decided to move it to Ruby on Rails. The React UI, the
deployment shape and the data already stored had to survive the change.

## Decision
**Two Rails 8.1 applications and two gems** (Ruby 4.0): `control` (API and workers), `runtime`, `unio_contracts`
(message contracts) and `unio_platform` (messaging, health, metrics, network policy). The plane boundary of ADR-0008 is
now a physical one: separate applications with separate Gemfiles and images.

**Layered, not "the Rails way" by default.** `app/domain` (plain Ruby) ← `app/use_cases` ← `app/adapters`,
`app/controllers`. ActiveRecord classes are persistence mappings without callbacks or business rules. Use cases get
their collaborators injected and return a `Result`; `Adapters::Container` is the only composition root. This keeps the
rules testable without a database and keeps the dependency direction checkable.

**Only the Rails parts in use** are loaded: no views, sessions, Active Job, Action Mailer or Active Storage.

**Long-running work runs in its own supervised processes** (`bin/workers`, `bin/runtime`) using the existing outbox,
inbox and quorum queues, not Active Job: the message contracts and delivery guarantees of ADR-0009 are the design, and a
job framework would add a second queue with different semantics.

**Wire and data compatibility.** API paths, JSON shapes, status and error codes, message contracts, table names,
database roles and ports are unchanged. Migrations are idempotent SQL that adopt the existing schema.

**Own MCP client in the runtime.** The gateway needs only `initialize` and the three list calls, but needs control of
things an SDK does not expose: connecting to the exact address the SSRF guard validated, ignoring proxy variables,
refusing redirects, and starting STDIO processes with a scrubbed environment in their own process group. It is
tested against the official Ruby `mcp` SDK as an independent server.

## Consequences
- **Protocol upkeep is now ours.** New MCP transport or lifecycle features must be added by hand. Revisit the official
  SDK when tool execution arrives (Phase 5).
- Ruby processes are multi-threaded but share one interpreter lock. The work here is I/O bound; CPU-heavy work would
  need more processes. No performance comparison with the previous implementation has been made.
- Compile-time checks and warnings-as-errors are gone. Tests, RuboCop, Brakeman and bundler-audit replace them.
- Deployments that did not use the bundled compose file must switch to the new environment variable names.
- Observable differences: enum query filters are case-insensitive, empty error responses have no content type, and
  only the API exports traces (the previous runtime traced nothing but its own health and metrics requests).
