# frozen_string_literal: true

module UnioContracts
  module Topology
    CONTROL_EXCHANGE = "unio.control.events" # Control -> Runtime (topic)
    RUNTIME_EXCHANGE = "unio.runtime.events" # Runtime -> Control (topic): acks, worker status, health, catalog
    RUNTIME_DLX = "unio.runtime.dlx"         # dead-letter exchange for the runtime's queues

    MCP_CONFIG_QUEUE = "unio.runtime.mcp-config"
    MCP_CONFIG_DLQ = "unio.runtime.mcp-config.dlq"

    # Runtime -> Control. Owned by Control (it consumes), mirrored dead-letter topology.
    CONTROL_DLX = "unio.control.dlx"
    RUNTIME_EVENTS_QUEUE = "unio.control.runtime-events"
    RUNTIME_EVENTS_DLQ = "unio.control.runtime-events.dlq"

    MAX_DELIVERY_ATTEMPTS = 5
  end

  module MessageTypes
    MCP_SERVER_CONFIG = "mcp-server.config"
    MCP_SERVER_CONFIG_ACK = "mcp-server.config-ack"
    WORKER_STATUS = "runtime.worker-status"
    MCP_SERVER_HEALTH = "mcp-server.health"
    MCP_SERVER_CATALOG = "mcp-server.catalog"

    def self.routing_key(type, version) = "#{type}.v#{version}"
  end
end
