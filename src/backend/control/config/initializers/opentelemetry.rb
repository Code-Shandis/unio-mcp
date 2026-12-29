# frozen_string_literal: true

# Request tracing for unio-api; a no-op unless OTEL_EXPORTER_OTLP_ENDPOINT is set.
UnioPlatform::Telemetry.configure(ENV.fetch("OTEL_SERVICE_NAME", "unio-api"))
