# frozen_string_literal: true

module Adapters
  module Messaging
    class HealthProbeWorker < UnioPlatform::PeriodicService
      def initialize(cycle:, interval:, **options)
        super(interval: [ interval, 5 ].max, **options)
        @cycle = cycle
      end

      def run_once = @cycle.call
    end
  end
end
