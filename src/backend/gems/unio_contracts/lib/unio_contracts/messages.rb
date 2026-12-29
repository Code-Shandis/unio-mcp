# frozen_string_literal: true

module UnioContracts
  # Full configuration snapshot (not a delta) so consumers are idempotent and order-tolerant via config_version.
  class McpServerConfigV1 < Message
    message_type MessageTypes::MCP_SERVER_CONFIG, version: 1

    field :server_id, :uuid
    field :tenant_id, :uuid
    field :config_version, :integer
    field :removed, :boolean
    field :enabled, :boolean
    field :name, :string
    field :transport, :string
    field :hosting_mode, :string
    field :environment, :string
    field :endpoint, :string, optional: true
    field :command, :string, optional: true
    field :arguments, :string_list
    field :connect_timeout_seconds, :integer
    field :max_retries, :integer
    field :credential_secret_ref, :string, optional: true
  end

  # Runtime -> Control: "I hold at least this configuration version". Carries the version the runtime ACTUALLY holds.
  class McpServerConfigAckV1 < Message
    message_type MessageTypes::MCP_SERVER_CONFIG_ACK, version: 1
    APPLIED = "applied"
    STALE = "stale"

    field :server_id, :uuid
    field :tenant_id, :uuid
    field :config_version, :integer
    field :outcome, :string
    field :runtime_instance_id, :uuid
    field :acked_at, :time
  end

  # Runtime -> Control: periodic liveness/registration of a runtime worker. Platform-level (not tenant-scoped).
  class WorkerStatusV1 < Message
    message_type MessageTypes::WORKER_STATUS, version: 1

    field :instance_id, :uuid
    field :role, :string
    field :build_version, :string
    field :started_at, :time
    field :reported_at, :time
    field :broker_connected, :boolean
    field :configured_servers, :integer
  end

  # Runtime -> Control: result of the latest connectivity probe. Sent on change and as a heartbeat; latest checked_at wins.
  class McpServerHealthV1 < Message
    message_type MessageTypes::MCP_SERVER_HEALTH, version: 1

    field :server_id, :uuid
    field :tenant_id, :uuid
    field :config_version, :integer
    field :status, :string
    field :error, :string, optional: true
    field :tool_count, :integer
    field :latency_ms, :integer
    field :checked_at, :time
  end

  # Runtime -> Control: what a server offers and the protocol it negotiated. Sent on change and at least hourly.
  class McpServerCatalogV1 < Message
    message_type MessageTypes::MCP_SERVER_CATALOG, version: 1
    MAX_ITEMS = 200 # capped by the sender, enforced again by the receiver

    field :server_id, :uuid
    field :tenant_id, :uuid
    field :config_version, :integer
    field :protocol_version, :string, optional: true
    field :server_name, :string, optional: true
    field :server_version, :string, optional: true
    field :tools, :catalog_items
    field :resources, :catalog_items
    field :prompts, :catalog_items
    field :discovered_at, :time
  end
end
