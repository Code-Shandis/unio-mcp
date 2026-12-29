# frozen_string_literal: true

module UseCases
  module McpServers
    class Get
      CACHE_TTL = 60

      def initialize(repository:, cache:)
        @repository = repository
        @cache = cache
      end

      def call(tenant_id:, id:)
        dto = @cache.fetch(Dto.cache_key(tenant_id, id), CACHE_TTL) do
          server = @repository.find(tenant_id, id)
          server && Dto.from(server)
        end
        dto ? Domain::Result.success(dto) : Dto.not_found
      end
    end
  end
end
