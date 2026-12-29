# frozen_string_literal: true

module UnioPlatform
  # OpenTelemetry tracing over OTLP/HTTP, only when an endpoint is configured. Call it from an initializer, before the
  # middleware stack is built, or request spans are never recorded. Export is fire-and-forget:
  # an unavailable collector never affects execution.
  module Telemetry
    module_function

    def configure(service_name)
      return false if ENV["OTEL_EXPORTER_OTLP_ENDPOINT"].to_s.empty?

      require "opentelemetry/sdk"
      require "opentelemetry/exporter/otlp"
      require "opentelemetry-instrumentation-rails"
      OpenTelemetry::SDK.configure do |c|
        c.service_name = service_name
        c.use_all
      end
      true
    rescue LoadError => e
      UnioPlatform.logger.warn("Tracing disabled: #{e.message}")
      false
    end

    # W3C traceparent of the active span, or nil.
    def trace_parent
      return nil unless defined?(OpenTelemetry::Trace)

      context = OpenTelemetry::Trace.current_span.context
      context.valid? ? "00-#{context.hex_trace_id}-#{context.hex_span_id}-#{context.trace_flags.sampled? ? '01' : '00'}" : nil
    end
  end
end
