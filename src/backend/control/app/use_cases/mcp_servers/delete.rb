# frozen_string_literal: true

module UseCases
  module McpServers
    class Delete
      def initialize(repository:, cache:, clock:)
        @repository = repository
        @cache = cache
        @clock = clock
      end

      def call(tenant_id:, id:)
        server = @repository.find(tenant_id, id)
        return Dto.not_found unless server

        server.soft_delete(@clock.call)
        @repository.save(server)
        @cache.delete(Dto.cache_key(tenant_id, id))
        Domain::Result.success(id)
      end
    end
  end
end
