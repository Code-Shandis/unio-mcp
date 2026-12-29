# ADR-0001: Modular monolith with Clean Architecture

- Status: Accepted
- Date: 2026-12-15

## Context
The platform has many bounded contexts but one team and strong consistency needs (tenancy, audit, permissions). Microservices would add distributed-systems cost before it is justified.

## Decision
One deployable API plus one worker host, layered Domain / Use cases / Adapters / delivery (Rails controllers and process entry points). Modules are folders/namespaces with explicit ports; the dependency rule is enforced by the architecture tests. (Layer names updated by ADR-0011.)

## Consequences
Simple operations and transactions. Extraction candidates (health prober, executors, audit sink) are pre-identified in the architecture doc. Discipline is enforced by tests, not convention.
