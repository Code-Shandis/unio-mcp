# frozen_string_literal: true

module UnioPlatform
  # Readiness aggregation. A check is critical (failure => Unhealthy, 503) or not (failure => Degraded, 200).
  # The plain-text body is what the admin UI reads.
  class Health
    Check = Data.define(:name, :critical, :probe)

    def initialize
      @checks = []
    end

    def add(name, critical: true, &probe)
      @checks << Check.new(name: name, critical: critical, probe: probe)
      self
    end

    def status
      failed = @checks.reject { |c| passes?(c) }
      return "Healthy" if failed.empty?

      failed.any?(&:critical) ? "Unhealthy" : "Degraded"
    end

    def self.response(status)
      [ status == "Unhealthy" ? 503 : 200, { "content-type" => "text/plain", "cache-control" => "no-store" }, [ status ] ]
    end

    private

    def passes?(check)
      check.probe.call ? true : false
    rescue StandardError => e
      UnioPlatform.logger.warn("Health check '#{check.name}' failed: #{e.class}: #{e.message}")
      false
    end
  end
end
