# frozen_string_literal: true

module UseCases
  module McpServers
    class SetEnabled
      def initialize(repository:, cache:, clock:)
        @repository = repository
        @cache = cache
        @clock = clock
      end

      def call(tenant_id:, id:, enabled:)
        server = @repository.find(tenant_id, id)
        return Dto.not_found unless server

        changed = enabled ? server.enable(@clock.call) : server.disable(@clock.call)
        return changed if changed.failure?

        @repository.save(server)
        @cache.delete(Dto.cache_key(tenant_id, id))
        Domain::Result.success(Dto.from(server))
      end
    end
  end
end
