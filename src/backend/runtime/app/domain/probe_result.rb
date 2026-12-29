# frozen_string_literal: true

module Domain
  # What a server offered when probed. Lists are capped and text truncated before leaving the gateway.
  Discovery = Data.define(:protocol_version, :server_name, :server_version, :tools, :resources, :prompts)

  ProbeResult = Data.define(:status, :error, :tool_count, :latency_ms, :discovery) do
    def initialize(status:, latency_ms:, error: nil, tool_count: 0, discovery: nil)
      super
    end

    def healthy? = status == "healthy"
  end
end
