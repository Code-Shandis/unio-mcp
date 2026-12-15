# ADR-0003: Tenant isolation: token claim + EF filter + PostgreSQL RLS

- Status: Accepted
- Date: 2026-12-15

## Context
Cross-tenant leakage is a critical risk (R5). A single layer of protection is one bug away from a breach.

## Decision
(1) Tenant id comes only from the validated JWT `tid` claim. (2) EF global query filter scopes every query. (3) PostgreSQL RLS with `FORCE ROW LEVEL SECURITY`, driven by `app.tenant_id` set on every connection open by `TenantConnectionInterceptor`; unset means no rows. (4) The runtime connects as `unio_app` (NOSUPERUSER, NOBYPASSRLS); migrations use a separate admin role.

## Consequences
Verified by integration tests against real PostgreSQL (including raw SQL with no WHERE clause as the runtime role). Cost: every tenant-owned table needs a policy in its migration; the architecture test requires aggregates to implement `ITenantOwned`. Cross-tenant admin/maintenance jobs need an explicit, audited elevated path (Phase 2).
