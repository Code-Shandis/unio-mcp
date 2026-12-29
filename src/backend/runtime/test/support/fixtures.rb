# frozen_string_literal: true

module Fixtures
  def server_config(**overrides)
    UnioContracts::McpServerConfigV1.new(**{
      server_id: SecureRandom.uuid, tenant_id: SecureRandom.uuid, config_version: 1, removed: false, enabled: true,
      name: "s", transport: "StreamableHttp", hosting_mode: "Remote", environment: "Development",
      endpoint: "https://example.com/mcp", command: nil, arguments: [], connect_timeout_seconds: 10, max_retries: 3,
      credential_secret_ref: nil
    }.merge(overrides))
  end
end
