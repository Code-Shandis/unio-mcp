# frozen_string_literal: true

require "digest"

module UseCases
  # Probes every enabled server from the runtime's own configuration copy. Needs no Control-plane access.
  class RunProbeCycle
    MAX_PARALLEL = 8

    def initialize(store:, prober:, clock:, stdio_interval:, on_probe: ->(_result) { }, wrap: ->(&work) { work.call })
      @store = store
      @prober = prober
      @clock = clock
      @stdio_interval = stdio_interval
      @on_probe = on_probe
      @wrap = wrap
    end

    def call
      targets = @store.probe_targets
      # Drop health and catalog rows for servers that are gone or no longer probed so stale "healthy" never lingers.
      @store.forget_all_except(targets.map(&:server_id))
      in_parallel(targets) { |target| probe(target) }
    end

    private

    def probe(target)
      previous = @store.find_health(target.server_id)
      return unless Domain::ReportingPolicy.probe_due?(target.transport, previous, target.config_version, @clock.call, @stdio_interval)

      result = @prober.probe(target)
      @on_probe.call(result)
      record(target, previous, result, @clock.call)
    end

    def record(target, previous, result, now)
      @store.transaction do
        report = Domain::ReportingPolicy.report_health?(previous, result, target.config_version, now)
        @store.save_health(target, result, checked_at: now, reported_at: report ? now : previous.reported_at)
        @store.enqueue(health_message(target, result, now)) if report
        record_catalog(target, result.discovery, now) if result.discovery
      end
    end

    def health_message(target, result, now)
      UnioContracts::McpServerHealthV1.new(
        server_id: target.server_id, tenant_id: target.tenant_id, config_version: target.config_version,
        status: result.status, error: result.error, tool_count: result.tool_count, latency_ms: result.latency_ms,
        checked_at: now)
    end

    # Queued for Control only when it changed (or hourly), so an idle server costs no traffic.
    def record_catalog(target, discovery, now)
      content = discovery.to_h.transform_values { |v| v.is_a?(Array) ? v.map(&:to_h) : v }
      hash = Digest::SHA256.hexdigest(JSON.generate(content))
      previous = @store.find_catalog(target.server_id)
      report = Domain::ReportingPolicy.report_catalog?(previous, hash, target.config_version, now)
      @store.save_catalog(target, content, content_hash: hash, discovered_at: now, reported_at: report ? now : previous.reported_at)
      return unless report

      @store.enqueue(UnioContracts::McpServerCatalogV1.new(
        server_id: target.server_id, tenant_id: target.tenant_id, config_version: target.config_version,
        discovered_at: now, **discovery.to_h))
    end

    # One failing server never stops the others; the first error is re-raised once the cycle is complete.
    def in_parallel(items)
      queue = Queue.new
      items.each { |i| queue << i }
      queue.close
      errors = Queue.new

      Array.new([ items.size, MAX_PARALLEL ].min) do
        Thread.new do
          while (item = queue.pop)
            begin
              @wrap.call { yield item }
            rescue StandardError => e
              errors << e
            end
          end
        end
      end.each(&:join)

      raise errors.pop unless errors.empty?
    end
  end
end
