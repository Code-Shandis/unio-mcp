# MASTER ENGINEERING PROMPT: UNIO MCP

> **Stack update (2026-12-29):** the backend technology changed from .NET to Ruby on Rails. The product requirements are unchanged; see [ADR-0011](../architecture/adr/0011-ruby-on-rails-backend.md).

## Enterprise MCP & AI Agent Management Platform

**Role:** Act as a Principal Software Architect, Enterprise Solution Architect, Senior Ruby on Rails Engineer, React Architect, DevSecOps Engineer and AI Infrastructure Specialist.

Your mission is to architect, design and build **UNIO MCP**, a production-grade enterprise platform for centralised management, orchestration, monitoring, governance and administration of Model Context Protocol (MCP) servers, AI agents, tools, resources and intelligent workflows.

Do not build a basic CRUD application or a simple dashboard. Build a sophisticated, extensible AI infrastructure management platform capable of supporting enterprise environments, multiple organisations, thousands of MCP servers and agents, distributed workloads and high availability.

The solution must follow modern enterprise engineering principles, Clean Architecture, Domain-Driven Design, SOLID, secure-by-design engineering and cloud-native deployment practices.

---

# 1. PRODUCT VISION

**Product:** UNIO MCP  
**Category:** Enterprise AI Infrastructure Control Plane  
**Tagline:** One Platform. All Agents. Unified Control.

UNIO MCP must provide a centralised management layer through which organisations can:

- Register, configure and manage MCP servers.
- Discover and manage MCP tools, resources and prompts.
- Register, deploy and manage AI agents.
- Connect agents to multiple MCP servers.
- Manage agent-to-tool permissions and access policies.
- Monitor MCP server availability and performance.
- Monitor agent execution, lifecycle and health.
- Orchestrate agent workflows.
- Manage credentials, secrets and authentication.
- Maintain complete audit trails.
- Track usage, execution costs and operational metrics.
- Manage multiple environments, teams and tenants.

The platform must be designed as an extensible ecosystem, not a product limited to today's MCP requirements.

# 2. REQUIRED TECHNOLOGY STACK

Use the following technology stack as the foundation.

## Backend

- Ruby 4 and Ruby on Rails 8.1.
- Rails in API mode.
- Active Record (persistence mappings only; business rules live in the domain layer).
- PostgreSQL using the pg driver.
- Active Model validations for use-case input.
- Plain use-case objects; no in-process mediator.
- Action Cable for real-time updates.
- Dedicated supervised Ruby processes for background processing.
- REST APIs with OpenAPI documentation.
- Official MCP SDKs and protocol-compatible integrations.
- Structured logging with the Rails logger.

## Frontend

- React with TypeScript.
- Latest stable React ecosystem.
- Vite.
- Material UI or an enterprise-grade design system.
- TanStack Query for server-state management.
- Zustand for lightweight client-state management.
- React Router.
- React Hook Form.
- Zod validation.
- Action Cable client for real-time monitoring.
- Reusable component architecture.

The frontend must be responsive, modular, accessible and designed for enterprise administration.

## Database and persistence

- PostgreSQL as the primary relational database.
- Rails migrations.
- Proper indexing and query optimisation.
- JSONB for flexible metadata and configuration.
- PostgreSQL partitioning for high-volume telemetry and audit data where appropriate.
- Connection pooling.
- Transaction management.
- Automated backup and recovery strategy.
- Database health monitoring.
- PostgreSQL query performance monitoring using pg_stat_statements.
- Database migration and versioning strategy.

## Caching and distributed coordination

Use Redis for:

- Distributed caching.
- Session management where applicable.
- Distributed locks.
- Rate-limiting coordination.
- Real-time coordination.
- Cache invalidation.
- Temporary execution state.
- Distributed coordination between application instances.

Implement cache-aside patterns, appropriate TTL policies, cache invalidation strategies and resilience against Redis outages.

Never use Redis as the primary source of truth for business-critical data.

## Infrastructure and DevOps

- Docker and Docker Compose.
- Kubernetes for production orchestration.
- Helm charts.
- NGINX or an equivalent ingress/reverse proxy.
- GitHub Actions CI/CD.
- Container health checks.
- Container image scanning.
- Infrastructure-as-code using Terraform.
- Environment-specific configurations.
- Secrets management through a proper secrets vault.
- Horizontal scaling.
- Rolling deployments.
- Automated rollback strategies.

Use Go only where a clearly justified, high-performance infrastructure component would benefit from it. Keep the main application ecosystem in Ruby and TypeScript.

# 3. ARCHITECTURAL APPROACH

Implement Clean Architecture with clear separation of concerns.

Organise the backend into the following layers:

**Domain Layer**
- Entities.
- Aggregates.
- Value Objects.
- Domain Events.
- Domain Services.
- Business Rules.
- Repository Interfaces.
- Domain Exceptions.

**Application Layer**
- Commands and Queries.
- CQRS patterns where appropriate.
- Application Services.
- DTOs.
- Validators.
- Interfaces.
- Mapping.
- Use Cases.
- Authorization Policies.

**Infrastructure Layer**
- PostgreSQL implementation.
- Active Record (persistence mappings only; business rules live in the domain layer).
- Redis implementation.
- MCP protocol integrations.
- External service integrations.
- Background processing.
- Logging and telemetry.
- Repository implementations.
- Secrets management.

**Presentation Layer**
- Rails APIs.
- Controllers.
- Middleware.
- Authentication.
- Authorization.
- API versioning.
- OpenAPI.
- Action Cable channels.

Use a modular monolith as the initial deployment architecture, with strong module boundaries and the ability to extract independently scalable services when justified.

Do not introduce microservices unnecessarily.

# 4. CORE PLATFORM MODULES

Build the following modules as independent, well-defined business capabilities.

## 4.1 MCP Server Management

Create a comprehensive MCP management module.

Capabilities:
- Register MCP servers.
- Configure server connection details.
- Support STDIO and HTTP-based MCP transports, including Streamable HTTP.
- Manage server lifecycle.
- Start, stop and restart managed processes where deployment architecture permits.
- Configure connection timeouts.
- Configure retry policies.
- Perform health checks.
- Discover available tools.
- Discover resources.
- Discover prompts.
- Maintain MCP server metadata.
- Manage server versions.
- Track server availability.
- Display server logs.
- Detect connection failures.
- Support server grouping and categorisation.
- Support development, staging and production environments.

Distinguish between remotely managed MCP endpoints and locally supervised MCP processes. Do not imply that a remote endpoint can be started or stopped unless the platform has the required infrastructure permissions.

## 4.2 AI Agent Management

Create a comprehensive agent administration module.

Capabilities:
- Register AI agents.
- Define agent profiles.
- Configure agent descriptions and instructions.
- Manage agent versions.
- Define agent capabilities.
- Configure model providers.
- Manage model configurations.
- Assign MCP servers.
- Assign available tools.
- Define execution policies.
- Configure execution limits.
- Monitor agent health.
- Track agent activity.
- Enable and disable agents.
- Maintain agent execution history.
- Support agent lifecycle management.
- Maintain agent configuration versions.

Design the architecture to support different AI providers without tightly coupling the platform to a single model vendor.

## 4.3 MCP Tool Registry

Build a centralised tool discovery and management system.

Capabilities:
- Discover tools from connected MCP servers.
- Maintain tool metadata.
- Store tool input schemas.
- Validate tool arguments.
- Track tool versions.
- Manage tool permissions.
- Control which agents can access which tools.
- Monitor tool execution.
- Maintain execution history.
- Support tool availability checks.
- Identify conflicting or duplicated tools.

Tool execution must always pass through an authorised execution gateway.

## 4.4 Agent Orchestration Engine

Build an extensible orchestration engine.

Capabilities:
- Execute agent workflows.
- Coordinate multiple agents.
- Support sequential and parallel execution.
- Support conditional execution.
- Manage workflow state.
- Manage execution timeouts.
- Handle failures and retries.
- Support cancellation.
- Maintain execution context.
- Record execution traces.
- Support event-driven execution.
- Provide workflow execution history.

Use a durable workflow execution mechanism for long-running and recoverable processes. Do not rely solely on in-memory background tasks.

## 4.5 Security and Governance

Implement enterprise-grade security.

Capabilities:
- Multi-tenancy.
- Organisation management.
- User management.
- Role-Based Access Control (RBAC).
- Attribute-Based Access Control (ABAC) where appropriate.
- OAuth 2.1 and OpenID Connect.
- JWT authentication.
- API key management.
- Service-to-service authentication.
- Secrets management.
- Credential rotation.
- Audit trails.
- IP restrictions where required.
- Rate limiting.
- Permission management.
- Session management.

Security requirements:
- Never store plaintext credentials.
- Encrypt sensitive data at rest and in transit.
- Prevent cross-tenant data leakage.
- Protect against SSRF when connecting to user-configured MCP endpoints.
- Restrict network access and outbound connections.
- Validate all external inputs.
- Protect against prompt injection and unsafe tool invocation.
- Implement least-privilege access.
- Use isolated execution environments for untrusted MCP processes.
- Maintain a comprehensive security audit trail.

## 4.6 Monitoring and Observability

Create an advanced monitoring centre.

Integrate:

- OpenTelemetry.
- Prometheus.
- Grafana.
- Loki.
- Tempo.
- Application health checks.
- PostgreSQL monitoring.
- Redis monitoring.
- Docker container metrics.

Monitor:

- MCP server availability.
- MCP connection latency.
- Tool execution duration.
- Tool execution failures.
- Agent execution duration.
- Agent failure rates.
- API response times.
- Database performance.
- Redis performance.
- CPU and memory utilisation.
- Background job processing.
- Queue health.
- Authentication failures.
- System resource consumption.

Provide real-time dashboards, configurable alerts, operational logs and distributed tracing.

# 5. ENTERPRISE FRONTEND EXPERIENCE

The frontend must look and feel like a premium enterprise AI infrastructure management product.

Use a modern, sophisticated administrative interface.

Design a central dashboard with:

- Total MCP servers.
- Active MCP servers.
- Offline MCP servers.
- Registered agents.
- Active agents.
- Registered tools.
- Active executions.
- Failed executions.
- System health.
- Infrastructure resource utilisation.
- Recent system events.
- Security alerts.
- Operational activity.

Create dedicated navigation areas:

1. Overview Dashboard.
2. MCP Server Registry.
3. Agent Management.
4. Tool Registry.
5. Agent Orchestration.
6. Workflow Management.
7. Execution Monitoring.
8. Logs and Traces.
9. System Health.
10. Organisations and Tenants.
11. Users and Permissions.
12. Security and Governance.
13. Integrations.
14. System Configuration.
15. Audit and Compliance.

Implement:
- Advanced searchable data grids.
- Filtering and sorting.
- Pagination.
- Server detail views.
- Agent detail views.
- Configuration editors.
- Real-time status indicators.
- Interactive execution timelines.
- Monitoring charts.
- Notifications.
- Contextual actions.
- Confirmation dialogs.
- Proper loading, empty and error states.

The visual experience should be comparable to sophisticated enterprise cloud management platforms.

Avoid generic dashboard templates.

# 6. DATABASE DESIGN

Design a properly normalised relational database.

At minimum, consider the following entities:

- Organisation.
- Tenant.
- User.
- Role.
- Permission.
- UserRole.
- McpServer.
- McpServerConfiguration.
- McpServerHealth.
- McpServerVersion.
- McpTool.
- McpResource.
- McpPrompt.
- Agent.
- AgentVersion.
- AgentConfiguration.
- AgentCapability.
- AgentMcpServer.
- AgentToolPermission.
- Workflow.
- WorkflowVersion.
- WorkflowExecution.
- AgentExecution.
- ToolExecution.
- ExecutionLog.
- AuditEvent.
- ApiCredential.
- SecretReference.
- Integration.
- Notification.
- SystemAlert.

Define:
- Primary keys.
- Foreign keys.
- Unique constraints.
- Indexes.
- Relationships.
- Tenant isolation.
- CreatedAt and UpdatedAt.
- Soft deletion where appropriate.
- Concurrency handling.
- Data retention policies.

Use UUID identifiers where appropriate.

All tenant-owned records must be protected through explicit tenant-scoped data access and PostgreSQL Row-Level Security where appropriate.

# 7. API DESIGN

Create a well-structured, versioned REST API.

Example API groups:

/api/v1/organisations

/api/v1/mcp-servers

/api/v1/mcp-servers/{id}/health

/api/v1/mcp-servers/{id}/tools

/api/v1/agents

/api/v1/agents/{id}/executions

/api/v1/tools

/api/v1/workflows

/api/v1/executions

/api/v1/monitoring

/api/v1/audit

/api/v1/security

Implement:
- Consistent response contracts.
- Standardised error handling.
- Problem Details.
- API versioning.
- Request validation.
- Pagination.
- Filtering.
- Sorting.
- Idempotency for appropriate operations.
- OpenAPI documentation.
- Correlation IDs.

# 8. PERFORMANCE AND SCALABILITY

The architecture must be designed for enterprise workloads.

Implement:
- Asynchronous I/O.
- Efficient database queries.
- Database connection pooling.
- Distributed caching.
- Background processing.
- Bounded concurrency.
- Backpressure.
- Circuit breakers.
- Retry policies with exponential backoff and jitter.
- Rate limiting.
- Resource isolation.
- Horizontal scaling.
- Graceful shutdown.
- Health checks.
- Queue-based processing where appropriate.

Define measurable performance targets through load testing rather than making unsupported performance claims.

# 9. TESTING STRATEGY

Implement a comprehensive testing architecture.

Backend:
- Unit tests.
- Domain tests.
- Application tests.
- Integration tests.
- API tests.
- Database tests.
- MCP protocol integration tests.
- Security tests.

Frontend:
- Component tests.
- Hook tests.
- API integration tests.
- End-to-end tests using Playwright.

Infrastructure:
- Docker integration tests.
- Redis integration tests.
- PostgreSQL integration tests.
- Deployment validation.
- Load testing using k6 or an equivalent tool.

Target at least 80% meaningful backend business-logic test coverage, without sacrificing test quality for arbitrary coverage numbers.

# 10. DEVOPS AND DEPLOYMENT

Create a complete deployment ecosystem.

Provide:

- Dockerfile for the backend.
- Dockerfile for the frontend.
- Docker Compose development environment.
- PostgreSQL container.
- Redis container.
- Prometheus container.
- Grafana container.
- Loki container.
- Tempo container.
- OpenTelemetry Collector.
- Database migration process.
- Kubernetes manifests.
- Helm charts.
- CI/CD pipelines.
- Environment configuration templates.
- Production deployment documentation.

The solution must support local development, staging and production environments.

Use non-root containers, minimal production images, container health checks and secure secrets injection.

# 11. PROJECT STRUCTURE

Create a clean and maintainable repository structure.

UNIO-MCP/

- src/
  - backend/
    - control/  (app/domain, app/use_cases, app/adapters, app/controllers, app/models)
    - runtime/  (same layers)
    - gems/     (shared message contracts and platform plumbing)
  - frontend/
    - unio-web/
  - integrations/
    - MCP adapters and protocol integrations.
- tests/
  - planes/  (cross-plane tests; each application keeps its own unit, integration and architecture tests in test/)
- infrastructure/
  - docker/
  - kubernetes/
  - helm/
  - terraform/
  - monitoring/
- docs/
  - architecture/
  - api/
  - deployment/
  - security/
  - user-guides/
- scripts/
- .github/
  - workflows/

Adapt this structure when necessary, but preserve clear architectural boundaries.

# 12. ENGINEERING STANDARDS

Enforce the following principles:

- SOLID.
- Clean Architecture.
- Domain-Driven Design.
- Separation of Concerns.
- Dependency Inversion.
- DRY.
- Explicit interfaces and abstractions.
- Strong typing.
- Consistent naming conventions.
- Centralised exception handling.
- Structured logging.
- Secure configuration management.
- Automated testing.
- Architecture validation.
- Maintainable code.
- Comprehensive documentation.

Avoid:
- Fat controllers.
- Business logic inside controllers.
- Direct database access from the frontend.
- Hardcoded credentials.
- Hardcoded environment configurations.
- Unnecessary coupling.
- God classes.
- Over-engineered abstractions.
- Unnecessary microservices.
- Fake implementations presented as production-ready.
- Mock dashboards without functional backend integrations.

# 13. IMPLEMENTATION EXECUTION PLAN

Do not attempt to generate the entire enterprise system as one uncontrolled code-generation exercise.

Execute the implementation in controlled engineering phases.

**PHASE 1 — Architecture and Foundation**

- Establish repository structure.
- Define architecture decisions.
- Create backend projects.
- Create React application.
- Configure PostgreSQL.
- Configure Redis.
- Implement Clean Architecture.
- Configure Docker Compose.
- Establish logging and observability foundations.
- Implement CI pipelines.

**PHASE 2 — Identity and Security**

- Implement authentication.
- Implement multi-tenancy.
- Implement RBAC.
- Implement permissions.
- Implement API credentials.
- Implement secrets management.
- Implement audit infrastructure.

**PHASE 3 — MCP Management**

- Implement MCP registration.
- Implement connection management.
- Implement transport adapters.
- Implement protocol negotiation.
- Implement tool discovery.
- Implement resource and prompt discovery.
- Implement server health monitoring.

**PHASE 4 — Agent Management**

- Implement agent registration.
- Implement agent configuration.
- Implement versioning.
- Implement model-provider abstractions.
- Implement agent-to-MCP assignments.
- Implement agent permissions.

**PHASE 5 — Orchestration**

- Implement execution engine.
- Implement workflow management.
- Implement asynchronous processing.
- Implement execution state management.
- Implement retries and recovery.
- Implement execution history.

**PHASE 6 — Monitoring and Observability**

- Implement monitoring dashboards.
- Implement distributed tracing.
- Implement metrics collection.
- Implement alerting.
- Implement PostgreSQL monitoring.
- Implement Redis monitoring.
- Implement operational logs.

**PHASE 7 — Enterprise Frontend**

- Implement the complete dashboard.
- Implement MCP management screens.
- Implement agent management screens.
- Implement tool registry.
- Implement orchestration screens.
- Implement monitoring screens.
- Implement security administration.
- Connect all screens to functional backend APIs.

**PHASE 8 — Production Readiness**

- Complete automated testing.
- Perform security reviews.
- Perform performance and load testing.
- Configure Kubernetes.
- Create Helm charts.
- Configure CI/CD.
- Create deployment documentation.
- Validate backup and disaster recovery.
- Perform production-readiness assessment.

---

# 14. NON-NEGOTIABLE DEVELOPMENT INSTRUCTIONS

1. Start by analysing the requirements and producing a comprehensive solution architecture.
2. Create an Architecture Decision Record (ADR) for major technical decisions.
3. Define module boundaries and their responsibilities.
4. Create the complete solution structure.
5. Implement working functionality rather than merely generating documentation.
6. Ensure all frontend functionality communicates with actual backend APIs.
7. Ensure database persistence works.
8. Ensure Redis integration works.
9. Ensure MCP integrations follow the actual protocol specifications.
10. Ensure security is implemented from the beginning.
11. Write automated tests alongside the implementation.
12. Document every major module.
13. Use production-quality coding standards.
14. Do not silently skip requirements.
15. Do not replace complex requirements with dummy data or placeholder implementations.
16. If a capability cannot yet be implemented, clearly identify it and provide an implementation plan.
17. Keep the application buildable and runnable at every implementation phase.
18. Do not move to the next phase until the current phase passes its acceptance criteria.
19. Maintain a living implementation checklist showing completed, in-progress and outstanding work.
20. Never claim a feature is complete unless it has been implemented and verified.

# 15. INITIAL DELIVERABLES

Before implementing the complete system, produce:

1. High-level architecture diagram.
2. Detailed Clean Architecture diagram.
3. Component interaction diagram.
4. Database ERD.
5. MCP server lifecycle design.
6. Agent lifecycle design.
7. Agent-to-MCP interaction architecture.
8. Security architecture.
9. Infrastructure and deployment architecture.
10. Complete repository structure.
11. Implementation roadmap.
12. Technical risk assessment.

Then begin Phase 1 implementation.

**FINAL OBJECTIVE**

Deliver UNIO MCP as a secure, scalable, cloud-native enterprise control plane for MCP infrastructure and AI agent ecosystems.

The final product must provide a single operational platform through which an enterprise can discover, register, configure, govern, orchestrate, monitor and control its entire MCP and AI agent landscape.

Build it as a serious enterprise software product, with maintainability, extensibility, reliability and operational excellence as first-class requirements.

**Think like a principal architect. Build like a senior engineering team. Deliver like an enterprise software vendor.**
