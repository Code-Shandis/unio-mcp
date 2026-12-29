# ADR-0002: In-house CQRS dispatcher instead of MediatR

- Status: Superseded by ADR-0011 (2026-12-29): use cases are plain objects called directly, so no dispatcher is needed
- Date: 2026-12-15

## Context
The brief allows MediatR 'where justified'. MediatR 13+ requires a commercial licence key; it is also reflection-heavy and hides control flow.

## Decision
A ~60-line `IDispatcher` with `ICommandHandler`/`IQueryHandler`, FluentValidation run before every handler, and `Result<T>` for expected failures (exceptions only for bugs/infrastructure faults).

## Consequences
No licensing risk, explicit and debuggable. Cross-cutting behaviours (auditing, transactions, authorisation) are added in the dispatcher in Phase 2. Uses `dynamic` dispatch today; can be swapped for source-generated dispatch if profiling shows a need.
