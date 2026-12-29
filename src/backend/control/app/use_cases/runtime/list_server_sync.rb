# frozen_string_literal: true

module UseCases
  module Runtime
    class ListServerSync
      def initialize(reader:, clock:)
        @reader = reader
        @clock = clock
      end

      def call(tenant_id:, limit: 100)
        now = @clock.call
        rows = @reader.server_sync(tenant_id, limit.clamp(1, 500))
        Domain::Result.success(rows.map { |row| present(row, now) })
      end

      private

      def present(row, now)
        {
          "serverId" => row[:id], "name" => row[:name], "environment" => row[:environment],
          "desiredConfigVersion" => row[:desired], "ackedConfigVersion" => row[:acked],
          "ackedAt" => row[:acked_at]&.utc&.iso8601(6),
          "syncState" => Domain::RuntimeSync.state(row[:desired], row[:acked]),
          "health" => Domain::RuntimeSync.health(row[:health_status], row[:health_checked_at], now),
          "healthError" => row[:health_error], "toolCount" => row[:tool_count], "latencyMs" => row[:latency_ms],
          "healthCheckedAt" => row[:health_checked_at]&.utc&.iso8601(6)
        }
      end
    end
  end
end
