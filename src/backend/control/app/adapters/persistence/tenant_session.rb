# frozen_string_literal: true

module Adapters
  module Persistence
    # Runs work in a transaction with the PostgreSQL variable that the Row-Level Security policies read.
    # The setting is transaction-local, so it can never leak to another request through a pooled connection.
    # Without it, RLS matches no rows (fail closed).
    module TenantSession
      module_function

      def with(tenant_id)
        ApplicationRecord.transaction do
          ApplicationRecord.connection.exec_query(
            "SELECT set_config('app.tenant_id', $1, true)", "tenant", [ tenant_id.to_s ])
          yield
        end
      end
    end
  end
end
