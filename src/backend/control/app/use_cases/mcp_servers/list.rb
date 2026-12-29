# frozen_string_literal: true

module UseCases
  module McpServers
    class List
      def initialize(repository:)
        @repository = repository
      end

      def call(tenant_id:, query:)
        invalid = Validation.failure(query)
        return invalid if invalid

        servers, total = @repository.list(tenant_id,
          search: query.search, environment: query.environment, status: query.status, sort: query.sort,
          page: query.page, page_size: query.page_size)

        Domain::Result.success(
          "items" => servers.map { |s| Dto.from(s) }, "page" => query.page, "pageSize" => query.page_size,
          "totalCount" => total, "totalPages" => total.fdiv(query.page_size).ceil)
      end
    end
  end
end
