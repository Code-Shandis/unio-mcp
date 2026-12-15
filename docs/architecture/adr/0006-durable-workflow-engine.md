# ADR-0006: Durable workflow execution (decision deferred to Phase 5)

- Status: Proposed
- Date: 2026-12-15

## Context
The brief requires durable, recoverable, long-running orchestration, not in-memory tasks.

## Decision
Candidates: (a) Temporal, (b) Elsa Workflows, (c) PostgreSQL-backed state machine with lease-based workers and a transactional outbox. A time-boxed spike at the start of Phase 5 will decide using failure-injection tests (worker kill mid-step, duplicate delivery, cancellation).

## Consequences
No orchestration code is written before the decision. Default if the spike is inconclusive: option (c), because it adds no new infrastructure.
