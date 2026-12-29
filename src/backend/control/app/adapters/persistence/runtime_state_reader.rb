# frozen_string_literal: true

module Adapters
  module Persistence
    # Read side of what the Runtime plane pushed to Control over the message channel.
    class RuntimeStateReader
      # The left joins keep servers the runtime has never acknowledged.
      FROM = <<~SQL
        FROM mcp_server s
        LEFT JOIN runtime_server_state a ON a.server_id = s.id AND a.tenant_id = s.tenant_id
        LEFT JOIN runtime_server_health h ON h.server_id = s.id AND h.tenant_id = s.tenant_id
        WHERE s.tenant_id = $1 AND s.deleted_at IS NULL
      SQL

      IN_SYNC = "(a.acked_config_version IS NOT NULL AND a.acked_config_version >= s.config_version)"

      def worker_summary(online_since:)
        {
          total: RuntimeWorkerRecord.count,
          online: RuntimeWorkerRecord.where(last_seen_at: online_since..).count,
          last_seen_at: RuntimeWorkerRecord.maximum(:last_seen_at)
        }
      end

      # [total, in_sync]
      def sync_counts(tenant_id)
        TenantSession.with(tenant_id) do
          row = select("SELECT count(*) AS total, count(*) FILTER (WHERE #{IN_SYNC}) AS in_sync #{FROM}", tenant_id).first
          [ row[:total], row[:in_sync] ]
        end
      end

      # Pending servers first.
      def server_sync(tenant_id, limit)
        TenantSession.with(tenant_id) do
          select(<<~SQL, tenant_id, limit)
            SELECT s.id, s.name, s.environment, s.config_version AS desired,
                   a.acked_config_version AS acked, a.acked_at,
                   h.status AS health_status, h.error AS health_error, h.tool_count, h.latency_ms, h.checked_at AS health_checked_at
            #{FROM}
            ORDER BY #{IN_SYNC}, s.name
            LIMIT $2
          SQL
        end
      end

      def catalog(tenant_id, server_id)
        TenantSession.with(tenant_id) do
          record = RuntimeServerCatalogRecord.find_by(server_id: server_id, tenant_id: tenant_id)
          record && record.attributes.symbolize_keys
        end
      end

      private

      def select(sql, *binds)
        ApplicationRecord.connection.exec_query(sql, "runtime_state", binds).then do |result|
          result.map { |row| row.to_h { |k, v| [ k.to_sym, result.column_types[k] ? result.column_types[k].deserialize(v) : v ] } }
        end
      end
    end
  end
end
