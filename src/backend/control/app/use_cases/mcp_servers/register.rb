# frozen_string_literal: true

module UseCases
  module McpServers
    class Register
      def initialize(repository:, endpoint_guard:, clock:)
        @repository = repository
        @endpoint_guard = endpoint_guard
        @clock = clock
      end

      def call(tenant_id:, command:)
        invalid = Validation.failure(command)
        return invalid if invalid

        endpoint = command.endpoint && Domain::McpServer::Endpoint.parse(command.endpoint)
        if endpoint
          allowed = @endpoint_guard.validate(endpoint)
          return allowed if allowed.failure?
        end

        created = build(tenant_id, command, endpoint)
        return created if created.failure?

        server = created.value
        return name_taken(server) if @repository.name_taken?(tenant_id, server.name, server.environment)

        @repository.add(server)
        Domain::Result.success(Dto.from(server))
      end

      private

      def build(tenant_id, command, endpoint)
        Domain::McpServer.register(
          tenant_id: tenant_id, name: command.name, description: command.description, transport: command.transport,
          hosting_mode: command.transport == "Stdio" ? "Supervised" : "Remote", environment: command.environment,
          endpoint: endpoint, command: command.command, arguments: command.arguments, group: command.group,
          tags: command.tags, connect_timeout_seconds: command.connect_timeout_seconds, max_retries: command.max_retries,
          credential_secret_ref: command.credential_secret_ref, now: @clock.call)
      end

      def name_taken(server)
        Domain::Result.failure(Domain::Error.conflict(
          "mcp_server.name_taken", "A server named '#{server.name}' already exists in #{server.environment}."))
      end
    end
  end
end
