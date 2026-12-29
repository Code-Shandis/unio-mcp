# frozen_string_literal: true

module UnioPlatform
  # Runs +run_once+ immediately and then every +interval+ seconds. A failure never ends the loop.
  class PeriodicService < Service
    def initialize(interval:, **options)
      super(**options)
      @interval = interval
    end

    def run_once = raise(NotImplementedError)

    private

    def run
      loop do
        begin
          wrap { run_once }
        rescue StandardError => e
          logger.warn("#{name} failed; will retry next interval: #{e.class}: #{e.message}")
        end
        break if pause(@interval)
      end
    end
  end
end
