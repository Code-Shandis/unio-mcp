# ENGINEERING COMMAND: UNIO MCP — THREE-PLANE ARCHITECTURE IMPLEMENTATION

> **Stack update (2026-12-29):** the backend technology changed from .NET to Ruby on Rails. The product requirements are unchanged; see [ADR-0011](../architecture/adr/0011-ruby-on-rails-backend.md).


## ROLE

Act as a Principal Enterprise Architect, Distributed Systems Architect, Senior Ruby on Rails Engineer, Cloud Infrastructure Architect and DevSecOps Specialist.

You are working on an existing enterprise solution called **UNIO MCP**.

Your task is to evolve its architecture into a sophisticated, production-grade, three-plane enterprise architecture.

This is an architectural implementation task, not a greenfield development project.

You MUST inspect the existing codebase, understand its current architecture, identify existing implementations and preserve all working functionality.

Do not blindly recreate existing modules, databases, APIs or infrastructure.

The objective is to separate the platform into three clearly defined architectural planes:

1. UNIO Control Plane.
2. UNIO Runtime Plane.
3. UNIO Observability Plane.

These planes must operate independently while communicating through well-defined, secure contracts.

---

# 1. TARGET ARCHITECTURE

Implement the following architecture:

UNIO MCP
│
├── 1. CONTROL PLANE
│   ├── Platform Administration
│   ├── MCP Registry
│   ├── Agent Registry
│   ├── Tool Registry
│   ├── Configuration Management
│   ├── Identity & Access Management
│   ├── Governance & Policies
│   ├── Workflow Definitions
│   ├── Runtime Provisioning
│   └── Operational Management
│
├── 2. RUNTIME PLANE
│   ├── MCP Connection Gateway
│   ├── MCP Execution Workers
│   ├── Agent Execution Engine
│   ├── Tool Execution Engine
│   ├── Workflow Execution Engine
│   ├── Execution Context Management
│   ├── Session Management
│   ├── Task Scheduling
│   ├── Retry & Recovery
│   └── Execution Isolation
│
└── 3. OBSERVABILITY PLANE
    ├── Metrics Collection
    ├── Distributed Tracing
    ├── Centralised Logging
    ├── Health Monitoring
    ├── Alert Management
    ├── Performance Analytics
    ├── Execution Analytics
    ├── Infrastructure Monitoring
    └── Audit & Compliance Reporting

Each plane must have explicit responsibilities, boundaries, interfaces and deployment considerations.

# 2. PLANE ONE — UNIO CONTROL PLANE

## Purpose

The Control Plane is the central management and administrative brain of UNIO MCP.

It must manage and govern the entire AI infrastructure ecosystem without directly performing long-running agent or tool execution.

## Responsibilities

### MCP Infrastructure Management
- Register MCP servers.
- Maintain MCP server configurations.
- Manage connection definitions.
- Manage transport configurations.
- Manage server versions.
- Maintain MCP metadata.
- Discover available tools, resources and prompts.
- Manage server lifecycle policies.
- Define runtime deployment configurations.

### AI Agent Management
- Register AI agents.
- Manage agent profiles.
- Manage agent instructions.
- Manage agent versions.
- Configure model providers.
- Assign MCP servers.
- Assign tools.
- Define agent capabilities.
- Manage agent execution policies.

### Governance
- Define permissions.
- Manage RBAC and ABAC.
- Define tool access policies.
- Define agent execution policies.
- Manage organisation boundaries.
- Manage tenant configurations.
- Maintain security policies.
- Manage credential references and rotation policies.

### Runtime Administration
- Provision execution environments.
- Register runtime workers.
- Maintain runtime configurations.
- Assign execution capacity.
- Manage worker availability.
- Request runtime scaling.
- Manage deployment configurations.
- Issue controlled lifecycle commands.

### Workflow Administration
- Create workflow definitions.
- Version workflows.
- Configure execution strategies.
- Assign agents to workflows.
- Define execution constraints.
- Manage workflow publishing and approval.

## Technical Implementation

Use:

- Rails 8.1 in API mode.
- Clean Architecture.
- PostgreSQL.
- Active Record (persistence mappings only; business rules live in the domain layer).
- Redis.
- Action Cable.
- Use-case objects with injected collaborators.
- OpenAPI.
- OAuth 2.1 / OpenID Connect.
- Background processing where appropriate.

The Control Plane owns the authoritative configuration and governance records.

The Runtime Plane must receive configuration through explicit contracts and versioned APIs or events.

Do not allow runtime workers to directly modify control-plane configuration tables.

---

# 3. PLANE TWO — UNIO RUNTIME PLANE

## Purpose

The Runtime Plane is the execution engine of UNIO MCP.

It is responsible for actually connecting to MCP servers, executing tools, coordinating AI agents and processing workflows.

This must be independently deployable and horizontally scalable.

The Control Plane must never become a bottleneck for execution workloads.

## Core Runtime Components

### 3.1 MCP Connection Gateway

Implement a centralised gateway responsible for:

- Establishing MCP connections.
- Supporting STDIO transport.
- Supporting Streamable HTTP transport.
- Managing connection pools where appropriate.
- Managing protocol sessions.
- Handling reconnections.
- Applying connection timeouts.
- Enforcing access policies.
- Managing transport failures.
- Performing protocol compatibility checks.

Ensure correct handling of MCP lifecycle, capability negotiation and protocol version compatibility.

### 3.2 MCP Execution Workers

Build independently deployable execution workers.

Responsibilities:

- Execute MCP tool calls.
- Retrieve MCP resources.
- Execute MCP prompts.
- Manage execution contexts.
- Enforce execution timeouts.
- Apply retry policies.
- Track execution results.
- Handle cancellation.
- Report execution telemetry.

Workers must be stateless where possible.

Persist durable execution state outside individual worker processes.

### 3.3 Agent Execution Engine

Build an extensible agent execution engine.

Responsibilities:

- Load approved agent configurations.
- Resolve model provider configurations.
- Load agent instructions.
- Resolve assigned MCP servers.
- Resolve available tools.
- Enforce agent permissions.
- Execute agent tasks.
- Manage conversation and execution context.
- Handle model-provider failures.
- Support execution cancellation.
- Track token usage and execution costs where available.

Implement provider abstraction interfaces so different LLM providers can be integrated without changing core execution logic.

### 3.4 Tool Execution Engine

Implement a secure tool execution subsystem.

Responsibilities:

- Resolve requested tools.
- Validate input schemas.
- Check authorisation.
- Apply execution policies.
- Enforce rate limits.
- Execute tool calls.
- Capture output.
- Handle errors.
- Track execution history.

Every tool execution must pass through a centralised policy enforcement mechanism.

Never allow an agent to bypass tool permissions.

### 3.5 Workflow Execution Engine

Implement durable workflow orchestration.

Support:

- Sequential workflows.
- Parallel workflows.
- Conditional branches.
- Multi-agent workflows.
- Dependency management.
- Execution checkpoints.
- Retries.
- Failure recovery.
- Cancellation.
- Workflow timeouts.
- Execution history.

Use a durable workflow engine or persistent state machine approach.

Evaluate Temporal or an equivalent workflow orchestration technology where its operational complexity is justified.

Do not depend exclusively on in-memory background execution for long-running workflows.

### 3.6 Runtime Isolation

Design the runtime to support:

- Separate worker pools.
- Tenant-aware execution.
- Resource limits.
- Execution quotas.
- Network isolation.
- Container-based isolation.
- Restricted outbound connectivity.
- Secret injection.
- Process lifecycle management.

Untrusted MCP servers and tools must not execute with unrestricted access to the host environment.

## Runtime Technology

Use:

- Long-running Ruby worker processes.
- Rails where APIs are required.
- Official MCP SDKs.
- PostgreSQL for durable execution records.
- Redis for ephemeral coordination and caching.
- RabbitMQ or another appropriate message broker for asynchronous communication.
- Docker.
- Kubernetes.
- OpenTelemetry.

Keep the runtime independent of the Control Plane's deployment lifecycle.

A Control Plane restart must not automatically terminate active execution workers or erase durable workflow state.

---

# 4. PLANE THREE — UNIO OBSERVABILITY PLANE

## Purpose

The Observability Plane is the intelligence and visibility layer of UNIO MCP.

It must provide complete visibility into the Control Plane, Runtime Plane, infrastructure and AI execution ecosystem.

It must collect telemetry without becoming a dependency that can stop critical execution workloads when monitoring is temporarily unavailable.

## 4.1 Metrics

Use Prometheus and OpenTelemetry Metrics.

Capture:

- MCP server availability.
- MCP connection latency.
- MCP request rates.
- MCP protocol errors.
- Tool execution duration.
- Tool execution success rate.
- Agent execution duration.
- Agent failure rates.
- Workflow execution statistics.
- API response times.
- Database performance.
- Redis performance.
- Worker utilisation.
- Queue depth.
- CPU utilisation.
- Memory utilisation.
- Token usage.
- Model-provider latency.
- Execution cost estimates.

Support configurable metrics retention and aggregation.

## 4.2 Distributed Tracing

Use OpenTelemetry and Grafana Tempo.

Implement distributed tracing across:

Control Plane → Message Broker → Runtime Worker → Agent Engine → MCP Gateway → MCP Server → Tool Execution.

Each execution must have trace identifiers and correlation identifiers.

Capture:

- Request lifecycle.
- Worker processing.
- MCP communication.
- Tool execution.
- Model-provider calls.
- Workflow transitions.
- Failures and retries.

Do not record sensitive prompt contents, credentials or confidential tool outputs in telemetry by default.

## 4.3 Centralised Logging

Use:

- The Rails logger.
- OpenTelemetry Logs.
- Grafana Loki.

Provide:

- Structured logs.
- Correlation IDs.
- Tenant-aware log metadata.
- Execution identifiers.
- Severity levels.
- Log retention policies.
- Searchable logs.
- Error aggregation.

Sensitive information must be redacted before telemetry ingestion.

## 4.4 Health Monitoring

Create a comprehensive health monitoring subsystem.

Monitor:

- Control Plane availability.
- Runtime worker availability.
- MCP connection health.
- Agent execution engine health.
- PostgreSQL availability.
- Redis availability.
- Message broker health.
- Kubernetes health.
- Monitoring infrastructure health.

Differentiate between:

- Liveness.
- Readiness.
- Dependency health.
- Operational health.

Implement configurable health-check intervals and failure thresholds.

## 4.5 Alert Management

Build an alerting framework.

Support alerts for:

- MCP servers becoming unavailable.
- Runtime workers becoming unhealthy.
- Excessive execution failures.
- High API latency.
- Database degradation.
- Redis failures.
- Queue backlogs.
- Resource exhaustion.
- Security violations.
- Unusual execution activity.

Support configurable severity, notification channels, alert acknowledgement and escalation policies.

## 4.6 Enterprise Analytics

Create an analytics layer that provides:

- MCP utilisation.
- Agent utilisation.
- Tool execution trends.
- Workflow performance.
- Execution costs.
- Token consumption.
- Model-provider comparisons.
- Failure trends.
- Infrastructure utilisation.
- Tenant usage statistics.

Separate operational telemetry from financial or billing records.

Use reliable persisted usage events for financial calculations.

---

# 5. INTER-PLANE COMMUNICATION ARCHITECTURE

This is a critical part of the implementation.

The three planes must not become tightly coupled.

Establish explicit communication contracts.

## Control Plane to Runtime Plane

Use versioned APIs and asynchronous messages for:

- Agent configuration publication.
- MCP server configuration publication.
- Tool assignment changes.
- Policy updates.
- Runtime provisioning.
- Worker registration.
- Worker lifecycle commands.
- Workflow execution requests.

## Runtime Plane to Control Plane

Communicate:

- Worker registration.
- Worker availability.
- Execution status.
- Configuration version acknowledgements.
- Runtime lifecycle events.
- Capacity information.

## Runtime Plane to Observability Plane

Publish:

- Metrics.
- Logs.
- Traces.
- Execution events.
- Performance data.
- Health events.

## Control Plane to Observability Plane

Publish:

- Configuration changes.
- Administrative events.
- Security events.
- Governance changes.
- Audit events.

## Communication Technologies

Use the most appropriate mechanism for each communication type:

- REST APIs for synchronous management operations.
- gRPC for high-performance internal service communication where justified.
- RabbitMQ for reliable asynchronous messaging.
- Action Cable for frontend real-time updates.
- OpenTelemetry for telemetry transmission.

Implement:

- Message versioning.
- Idempotent consumers.
- Retry handling.
- Dead-letter queues.
- Outbox pattern.
- Inbox/deduplication pattern.
- Correlation IDs.
- Distributed tracing propagation.

Do not use Redis Pub/Sub as the only transport for critical business events because it does not provide durable message delivery guarantees.

---

# 6. DATA OWNERSHIP AND STORAGE BOUNDARIES

Define clear data ownership.

### Control Plane PostgreSQL

Owns:

- Organisations.
- Tenants.
- Users.
- Permissions.
- MCP registrations.
- Agent definitions.
- Tool metadata.
- Configuration versions.
- Governance policies.
- Workflow definitions.
- Administrative records.

### Runtime Persistence

Owns:

- Execution records.
- Workflow execution state.
- Worker registrations.
- Task state.
- Execution checkpoints.
- Tool execution records.
- Agent execution records.

Runtime data may use a dedicated PostgreSQL database or isolated schema depending on deployment requirements.

### Observability Storage

Use purpose-built storage:

- Prometheus for metrics.
- Tempo for traces.
- Loki for logs.
- PostgreSQL for structured operational and audit records where appropriate.

Do not turn the main transactional PostgreSQL database into a dumping ground for all high-volume telemetry.

Establish retention, archival and deletion policies.

---

# 7. DEPLOYMENT ARCHITECTURE

Design all three planes for independent deployment.

The initial implementation may run as a modular monolith plus separate runtime workers and observability services, but the boundaries must support future separation.

Target deployment topology:

UNIO CONTROL PLANE
- unio-api
- unio-admin-frontend
- unio-control-workers

UNIO RUNTIME PLANE
- unio-mcp-gateway
- unio-agent-workers
- unio-tool-workers
- unio-workflow-workers

UNIO OBSERVABILITY PLANE
- opentelemetry-collector
- prometheus
- grafana
- loki
- tempo
- alertmanager

SHARED INFRASTRUCTURE
- PostgreSQL
- Redis
- RabbitMQ
- Kubernetes
- Secrets Vault

Create separate Docker images and deployment configurations for independently scalable components.

Use Kubernetes namespaces, resource quotas, network policies, readiness probes and liveness probes.

Provide development Docker Compose and production Kubernetes/Helm deployment configurations.

---

# 8. FRONTEND ARCHITECTURE

Extend the existing React application to expose the three-plane architecture.

Create a dedicated top-level navigation structure:

**UNIO CONTROL**
- Overview.
- MCP Registry.
- Agent Registry.
- Tool Registry.
- Workflow Definitions.
- Governance.
- Organisations.
- Access Management.
- Runtime Administration.

**UNIO RUNTIME**
- Runtime Overview.
- MCP Connections.
- Active Workers.
- Agent Executions.
- Tool Executions.
- Workflow Executions.
- Execution Queue.
- Runtime Capacity.

**UNIO OBSERVABILITY**
- System Health.
- Metrics Explorer.
- Distributed Traces.
- Centralised Logs.
- Alerts.
- Performance Analytics.
- Infrastructure Monitoring.
- Execution Analytics.

Create an executive-level unified overview showing the operational state of all three planes.

Users must be able to drill down from an overall health indicator into individual services, servers, workers, agents and executions.

Use real backend data. Do not populate the final dashboard with fabricated operational metrics.

---

# 9. SECURITY BOUNDARIES

Implement security between all three planes.

Requirements:

- Service-to-service authentication.
- Short-lived access tokens.
- Workload identity where supported.
- Least-privilege permissions.
- Mutual TLS where appropriate.
- Network segmentation.
- Tenant isolation.
- Secrets vault integration.
- Credential rotation.
- Signed and validated messages where appropriate.
- Audit logging.
- Secure configuration distribution.

The Runtime Plane must not have unrestricted administrative access to the Control Plane.

The Observability Plane must not be able to modify business configurations or execute MCP tools.

The Control Plane must only issue authorised runtime commands.

The Runtime Plane must enforce execution-time permissions, not merely trust configuration published by the Control Plane.

---

# 10. ARCHITECTURAL RESILIENCE

Implement the following failure scenarios.

1. Control Plane becomes unavailable while Runtime Plane is executing active workflows.
2. Redis becomes unavailable.
3. RabbitMQ becomes unavailable.
4. An MCP server becomes unavailable.
5. An individual runtime worker crashes.
6. PostgreSQL experiences temporary connectivity loss.
7. Observability infrastructure becomes unavailable.
8. A tenant exceeds execution quotas.
9. An agent repeatedly invokes a failing tool.
10. A configuration update fails during deployment.

Define recovery strategies, failure isolation, retry policies and appropriate degraded operating modes.

Critical execution must not depend on a live administrative dashboard.

Observability failures must not cause execution failures.

Configuration changes must be versioned and safely distributed.

---

# 11. REQUIRED IMPLEMENTATION DELIVERABLES

Before modifying code:

1. Inspect the existing repository.
2. Map existing components to the three planes.
3. Identify architectural overlaps.
4. Identify missing components.
5. Identify dependency violations.
6. Produce a target architecture diagram.
7. Produce a deployment topology diagram.
8. Produce an inter-plane communication diagram.
9. Produce a data ownership diagram.
10. Produce an implementation and migration plan.

Then implement the architecture incrementally.

For every component:

- Define its responsibility.
- Define its interfaces.
- Define its dependencies.
- Define its persistence requirements.
- Define its communication contracts.
- Implement automated tests.
- Provide operational documentation.

Do not break existing working APIs or database structures without a documented migration strategy.

---

# 12. ACCEPTANCE CRITERIA

The architecture is not considered complete until:

- The three planes have clear architectural boundaries.
- Control Plane and Runtime Plane can be deployed independently.
- Runtime workers can execute without requiring the frontend or administrative API to remain online.
- Runtime execution state survives worker restarts.
- Observability collects metrics, logs and traces from all planes.
- PostgreSQL and Redis are integrated correctly.
- Messaging supports reliable asynchronous communication.
- Inter-plane communication is authenticated.
- Tenant isolation is enforced.
- Runtime execution policies are enforced.
- Failure scenarios have been tested.
- CI/CD supports independent deployment.
- Docker and Kubernetes deployment configurations are functional.
- Automated architecture and integration tests pass.
- Documentation reflects the actual implementation.

---

# FINAL ENGINEERING DIRECTIVE

Build UNIO MCP as a genuine three-plane enterprise platform.

Think of the architecture as:

CONTROL PLANE = DECIDE, CONFIGURE, GOVERN AND MANAGE.

RUNTIME PLANE = EXECUTE, PROCESS, ORCHESTRATE AND DELIVER.

OBSERVABILITY PLANE = MONITOR, ANALYSE, DETECT AND REPORT.

These three planes must operate as one cohesive ecosystem while maintaining independent responsibilities, deployment lifecycles, security boundaries and scaling characteristics.

Prioritise architectural integrity over implementation speed.

Do not simply create three folders or rename existing projects.

Implement real architectural separation through code boundaries, communication contracts, data ownership, deployment topology and failure isolation.

**The final result must position UNIO MCP as an enterprise-grade AI infrastructure control platform capable of managing a distributed ecosystem of MCP servers, AI agents, tools and intelligent workflows.**