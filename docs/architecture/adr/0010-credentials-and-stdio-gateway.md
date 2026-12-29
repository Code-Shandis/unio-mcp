# ADR-0010: Credential references and the STDIO gateway

- Status: Accepted
- Date: 2026-12-17

## Context
The gateway must authenticate to remote MCP servers and must be able to run local (STDIO) MCP servers. Both are dangerous if done naively:
a stored secret travels through the database, the outbox, the broker and the API; a STDIO "command" is, by definition, code that the
platform executes on a host on behalf of a tenant.

## Decision
**Credentials are references, resolved only inside the Runtime plane.**
- `credentialSecretRef` holds `env:NAME` or `file:NAME`. Control validates the shape and rejects anything else, so a secret value
  pasted into the field is refused rather than stored and published in clear text.
- The runtime resolves the reference at probe time. Lookups are **namespaced per tenant**: `env:NAME` reads `UNIO_SECRET_<TENANTID>_<NAME>`,
  `file:NAME` reads `<GATEWAY_SECRETS_DIRECTORY>/<tenantId>/<NAME>`. A tenant can therefore never name an arbitrary runtime variable
  (connection strings, signing key) or another tenant's secret; names are restricted to a safe character set and files must resolve inside
  the tenant directory.
- HTTP servers receive `Authorization: Bearer <secret>`. It is only sent over https (plain http only in the explicit local-development
  mode), to the address the SSRF guard validated, with redirects disabled so the header cannot follow a 30x to another host.
- Errors name the reference, never the value; the value is scrubbed from any exception text before it is stored as health data.
- A server that answers 401/403 is reported `unauthorized`; an unresolvable reference is `credential_error`. Neither is "unreachable".

**STDIO is opt-in, allow-listed and sandboxed by construction.**
- `GATEWAY_STDIO_ENABLED` is **false** by default. Even when true, only commands exactly matching `GATEWAY_STDIO_ALLOWED_COMMANDS` start.
- No shell: arguments are passed as a list. The child runs in an isolated working directory.
- The child's environment is **scrubbed**: every variable of the runtime process that is not in `GATEWAY_STDIO_INHERIT_ENVIRONMENT` is removed, so the
  child never sees the runtime's database credentials or message-signing key. The tenant's credential, if any, arrives as `UNIO_MCP_CREDENTIAL`.
- A STDIO probe starts a process, so it runs every `GATEWAY_STDIO_PROBE_INTERVAL_MINUTES` (default 5) and immediately after a configuration change.
  The process lives only for the probe.

## Consequences
- **Allow-listing a command is trusting whoever can register servers with arguments for it.** An interpreter or launcher (`node`, `npx`,
  `python`, `sh`, `ruby`) lets those arguments run arbitrary code. Allow-list dedicated wrapper executables, and run the runtime with
  no more privilege than the allow-listed programs need (container, read-only filesystem, no extra capabilities, network policy).
- The scrubbed environment protects secrets held in the runtime's *environment*; it is not a sandbox. A child still runs as the
  runtime's OS user and can read files that user can read. Container/OS isolation remains the real boundary.
- Long-lived supervised processes (restart policy, resource limits, per-execution lifecycle) belong to the execution engine (Phase 5);
  this slice only probes and discovers.
- Secrets provisioned per tenant by an operator; a vault-backed provider (`vault:`) can be added behind the same resolver without
  changing the contract or Control.
