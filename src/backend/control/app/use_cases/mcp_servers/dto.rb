# frozen_string_literal: true

module UseCases
  module McpServers
    # The public representation of a server (also what is cached). The credential reference is never exposed.
    module Dto
      module_function

      def from(server)
        {
          "id" => server.id, "name" => server.name, "description" => server.description,
          "transport" => server.transport, "hostingMode" => server.hosting_mode, "environment" => server.environment,
          "status" => server.status, "group" => server.group, "endpoint" => server.endpoint, "command" => server.command,
          "arguments" => server.arguments.to_a, "tags" => server.tags.to_a,
          "connectTimeoutSeconds" => server.connect_timeout_seconds, "maxRetries" => server.max_retries,
          "canControlLifecycle" => server.lifecycle_controllable?,
          "createdAt" => server.created_at.utc.iso8601(6), "updatedAt" => server.updated_at.utc.iso8601(6)
        }
      end

      def cache_key(tenant_id, id) = "t:#{tenant_id}:mcp-server:#{id}"

      def not_found = Domain::Result.failure(Domain::Error.not_found("mcp_server.not_found", "MCP server not found."))
    end
  end
end
