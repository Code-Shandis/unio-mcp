# frozen_string_literal: true

module Domain
  # When probe results are worth a message: on change, and as a heartbeat so Control can tell
  # "still healthy" from "the runtime stopped probing".
  module ReportingPolicy
    HEARTBEAT_EVERY = 5 * 60
    CATALOG_REFRESH_EVERY = 3600

    module_function

    def report_health?(previous, result, config_version, now)
      previous.nil? || previous.status != result.status || previous.tool_count != result.tool_count ||
        previous.error != result.error || previous.config_version != config_version ||
        previous.reported_at.nil? || now - previous.reported_at >= HEARTBEAT_EVERY
    end

    def report_catalog?(previous, content_hash, config_version, now)
      previous.nil? || previous.content_hash != content_hash || previous.config_version != config_version ||
        previous.reported_at.nil? || now - previous.reported_at >= CATALOG_REFRESH_EVERY
    end

    # A STDIO probe starts a process, so it runs far less often than an HTTP probe
    # (but immediately after a configuration change).
    def probe_due?(transport, previous, config_version, now, stdio_interval)
      return true unless transport == "Stdio"

      previous.nil? || previous.config_version != config_version || now - previous.checked_at >= stdio_interval
    end
  end
end
