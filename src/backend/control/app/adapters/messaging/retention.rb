# frozen_string_literal: true

module Adapters
  module Messaging
    # Control-plane pruning of messaging bookkeeping. Unpublished outbox rows are never deleted.
    class Retention < UnioPlatform::PeriodicService
      def initialize(options:, **service_options)
        super(interval: options.interval_seconds, **service_options)
        @options = options
        @pruned = UnioPlatform::Metrics.counter(:unio_control_retention_pruned_total, "Rows pruned", labels: [ :table ])
      end

      def run_once(now = Time.now.utc)
        deleted = {
          "outbox_message" => OutboxMessageRecord.where.not(published_at: nil).where(published_at: ...@options.outbox_cutoff(now)).delete_all,
          "control_inbox_message" => ControlInboxRecord.where(processed_at: ...@options.inbox_cutoff(now)).delete_all,
          "runtime_worker" => RuntimeWorkerRecord.where(last_seen_at: ...@options.worker_cutoff(now)).delete_all
        }
        deleted.each { |table, count| @pruned.increment(by: count, labels: { table: table }) }
        Rails.logger.info("Retention pruned #{deleted}") if deleted.values.sum.positive?
        deleted
      end
    end
  end
end
