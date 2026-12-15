# ADR-0005: SSRF protection for user-configured endpoints

- Status: Accepted
- Date: 2026-12-15

## Context
Users register arbitrary MCP URLs that the platform will call from inside the network (R3).

## Decision
`IEndpointGuard`: http/https only, no embedded credentials, optional port allow-list, DNS resolution with every address checked against loopback/private/link-local/CGNAT/metadata/multicast ranges, per-deployment allow-listed hosts for in-cluster services. Unresolvable hosts are rejected.

## Consequences
Registration-time validation is necessary but not sufficient (DNS rebinding). The Phase 3 transport adapter MUST re-resolve, validate and pin the IP at connect time and apply redirect limits; network policies are the backstop in Kubernetes. Tracked in the checklist.
