# frozen_string_literal: true

module UseCases
  module Runtime
    # Platform-level worker figures are aggregates only: instance ids are infrastructure detail.
    class Status
      def initialize(reader:, clock:)
        @reader = reader
        @clock = clock
      end

      def call(tenant_id:)
        workers = @reader.worker_summary(online_since: @clock.call - Domain::RuntimeSync::WORKER_ONLINE_WINDOW)
        total, in_sync = @reader.sync_counts(tenant_id)
        Domain::Result.success(
          "workersOnline" => workers[:online], "workersTotal" => workers[:total],
          "lastWorkerSeenAt" => workers[:last_seen_at]&.utc&.iso8601(6),
          "serversTotal" => total, "serversInSync" => in_sync, "serversPending" => total - in_sync)
      end
    end
  end
end
