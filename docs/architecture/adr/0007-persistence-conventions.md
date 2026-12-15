# ADR-0007: Persistence conventions

- Status: Accepted
- Date: 2026-12-15

## Context
Consistency across modules and operator-friendly SQL.

## Decision
snake_case naming; UUID keys; `timestamptz`; JSONB for flexible lists/config; optimistic concurrency via PostgreSQL `xmin` as a shadow property (domain stays persistence-ignorant; the column is not created by migrations); soft delete via `deleted_at` with partial unique indexes; migrations are applied by `UNIO.Api --migrate` using an admin connection, never by the runtime role; high-volume tables will be monthly range-partitioned when introduced (Phase 3/6).

## Consequences
Hand-edited migration lines must be preserved when regenerating (the `xmin` column removal, RLS and grants SQL). A CI check that applies migrations to a clean database is planned.
