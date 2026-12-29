# frozen_string_literal: true

module Adapters
  module Messaging
    class StartupReconciler < UnioPlatform::Service
      ATTEMPTS = 5

      def initialize(reacknowledge:, **options)
        super(**options)
        @reacknowledge = reacknowledge
      end

      private

      def run
        (1..ATTEMPTS).each do |attempt|
          count = wrap { @reacknowledge.call }
          logger.info("Queued #{count} startup acknowledgements")
          break
        rescue StandardError => e
          logger.warn("Startup acknowledgement reconcile failed (attempt #{attempt}/#{ATTEMPTS}): #{e.message}")
          break if pause(2 * attempt)
        end
      end
    end
  end
end
