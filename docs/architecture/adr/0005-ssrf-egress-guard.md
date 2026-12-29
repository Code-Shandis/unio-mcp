# ADR-0005: SSRF protection for user-configured endpoints

- Status: Accepted
- Date: 2026-12-15

## Context
Users register arbitrary MCP URLs that the platform will call from inside the network (R3).

## Decision
`Adapters::Security::EgressGuard` (registration) and `Adapters::Gateway::EndpointGuard` (connection time): http/https only, no embedded credentials, optional port allow-list, DNS resolution with every address checked against loopback/private/link-local/CGNAT/metadata/multicast ranges, per-deployment allow-listed hosts for in-cluster services. Unresolvable hosts are rejected.

## Consequences
Registration-time validation is necessary but not sufficient (DNS rebinding). The runtime gateway re-resolves, validates and pins the IP at connect time and follows no redirects; network policies are the backstop in Kubernetes. Tracked in the checklist.
