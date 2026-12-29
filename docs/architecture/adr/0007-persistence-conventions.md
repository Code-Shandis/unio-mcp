# ADR-0007: Persistence conventions

- Status: Accepted
- Date: 2026-12-15

## Context
Consistency across modules and operator-friendly SQL.

## Decision
snake_case naming; UUID keys; `timestamptz`; JSONB for flexible lists/config; optimistic concurrency via the PostgreSQL `xmin` system column (never created by migrations); soft delete via `deleted_at` with partial unique indexes; migrations are applied by `bin/migrate` with an admin connection, never by a runtime role; migrations are idempotent SQL so they adopt the schema created before ADR-0011, and no schema dump is kept because a dump would lose RLS and grants; high-volume tables will be monthly range-partitioned when introduced (Phase 3/6).

## Consequences
Every test run applies the migrations to a clean database.
