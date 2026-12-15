# ADR-0004: Redis is a cache, fails open, never a source of truth

- Status: Accepted
- Date: 2026-12-15

## Context
Redis outages must not become API outages, and business data must never live only in Redis.

## Decision
Cache-aside via `ICacheService` over `IDistributedCache`; tenant-prefixed keys; 60 s TTL; explicit invalidation on writes; misses are never cached; `AbortOnConnectFail=false` with sub-second timeouts; all cache exceptions are logged and swallowed. Readiness reports Redis as Degraded (not Unhealthy).

## Consequences
Verified by a test that stops the Redis container and continues to serve reads and writes. Known gap: no stampede protection yet; distributed locks fall back to PostgreSQL advisory locks (Phase 5).
