# frozen_string_literal: true

module Adapters
  module Messaging
    class Heartbeat < UnioPlatform::PeriodicService
      def initialize(interval: 30, **options)
        super
        @beats = UnioPlatform::Metrics.counter(:unio_worker_heartbeats_total, "Control worker heartbeats")
      end

      def run_once
        @beats.increment
        Rails.logger.debug("Control worker heartbeat")
      end
    end
  end
end
