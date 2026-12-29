# frozen_string_literal: true

module Api
  module V1
    # What the Runtime plane has reported back to Control. Read-only; Control never calls the runtime.
    class RuntimeController < BaseController
      include RequestBinding

      def summary
        render_result container.runtime_status.call(tenant_id:)
      end

      def servers
        render_result container.list_server_sync.call(tenant_id:, limit: query_integer("limit", 100))
      end

      def catalog
        return head(:not_found) unless server_id

        render_result container.server_catalog.call(tenant_id:, id: server_id)
      end
    end
  end
end
