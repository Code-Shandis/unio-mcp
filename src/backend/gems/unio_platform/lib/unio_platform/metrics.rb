# frozen_string_literal: true

require "prometheus/client"
require "prometheus/client/formats/text"

module UnioPlatform
  # One registry per process, scraped at /metrics.
  module Metrics
    CONTENT_TYPE = Prometheus::Client::Formats::Text::CONTENT_TYPE
    @lock = Mutex.new

    class << self
      def registry = Prometheus::Client.registry

      def counter(name, docstring, labels: []) = fetch(name) { registry.counter(name, docstring: docstring, labels: labels) }
      def gauge(name, docstring, labels: []) = fetch(name) { registry.gauge(name, docstring: docstring, labels: labels) }

      def histogram(name, docstring, labels: [], buckets: Prometheus::Client::Histogram::DEFAULT_BUCKETS)
        fetch(name) { registry.histogram(name, docstring: docstring, labels: labels, buckets: buckets) }
      end

      def render
        sample_process
        Prometheus::Client::Formats::Text.marshal(registry)
      end

      private

      def fetch(name)
        @lock.synchronize { registry.get(name) || yield }
      end

      def sample_process
        times = Process.times
        gauge(:ruby_process_cpu_time_seconds_total, "CPU time used by this process").set(times.utime + times.stime)
        return unless File.readable?("/proc/self/status")

        rss = File.read("/proc/self/status")[/^VmRSS:\s+(\d+)/, 1]
        gauge(:ruby_process_memory_working_set_bytes, "Resident memory of this process").set(rss.to_i * 1024) if rss
      end
    end

    # Rack middleware: request duration by method and status.
    class HttpMiddleware
      def initialize(app)
        @app = app
      end

      def call(env)
        started = Process.clock_gettime(Process::CLOCK_MONOTONIC)
        status = 500
        response = @app.call(env)
        status = response[0]
        response
      ensure
        Metrics.histogram(:http_server_request_duration_seconds, "HTTP server request duration",
          labels: %i[http_request_method http_response_status_code])
          .observe(Process.clock_gettime(Process::CLOCK_MONOTONIC) - started,
            labels: { http_request_method: env["REQUEST_METHOD"].to_s, http_response_status_code: status.to_s })
      end
    end
  end
end
