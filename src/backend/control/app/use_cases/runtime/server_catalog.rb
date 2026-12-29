# frozen_string_literal: true

module UseCases
  module Runtime
    # What a server offers, as last discovered by the runtime. Control never contacts the server.
    class ServerCatalog
      def initialize(repository:, reader:, clock:)
        @repository = repository
        @reader = reader
        @clock = clock
      end

      def call(tenant_id:, id:)
        # Another tenant's server id is indistinguishable from a missing one.
        return McpServers::Dto.not_found unless @repository.find(tenant_id, id)

        catalog = @reader.catalog(tenant_id, id)
        Domain::Result.success(catalog ? present(id, catalog) : empty(id))
      end

      private

      def present(id, c)
        {
          "serverId" => id, "discovered" => true, "stale" => Domain::RuntimeSync.catalog_stale?(c[:discovered_at], @clock.call),
          "protocolVersion" => c[:protocol_version], "serverName" => c[:server_name], "serverVersion" => c[:server_version],
          "tools" => c[:tools], "resources" => c[:resources], "prompts" => c[:prompts],
          "discoveredAt" => c[:discovered_at].utc.iso8601(6)
        }
      end

      def empty(id)
        {
          "serverId" => id, "discovered" => false, "stale" => false, "protocolVersion" => nil, "serverName" => nil,
          "serverVersion" => nil, "tools" => [], "resources" => [], "prompts" => [], "discoveredAt" => nil
        }
      end
    end
  end
end
