# frozen_string_literal: true

module Adapters
  module Messaging
    # Runtime-plane pruning of its own outbox and inbox. Unpublished outbox rows are never deleted.
    class Retention < UnioPlatform::PeriodicService
      def initialize(options:, **service_options)
        super(interval: options.interval_seconds, **service_options)
        @options = options
        @pruned = UnioPlatform::Metrics.counter(:unio_runtime_retention_pruned_total, "Rows pruned", labels: [ :table ])
      end

      def run_once(now = Time.now.utc)
        deleted = {
          "outbox_message" => OutboxRecord.where.not(published_at: nil).where(published_at: ...@options.outbox_cutoff(now)).delete_all,
          "inbox_message" => InboxRecord.where(processed_at: ...@options.inbox_cutoff(now)).delete_all
        }
        deleted.each { |table, count| @pruned.increment(by: count, labels: { table: table }) }
        Rails.logger.info("Retention pruned #{deleted}") if deleted.values.sum.positive?
        deleted
      end
    end
  end
end
