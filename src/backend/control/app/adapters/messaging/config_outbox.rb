# frozen_string_literal: true

module Adapters
  module Messaging
    # Writes the full configuration snapshot of a changed server to the transactional outbox.
    # Must be called inside the transaction that changes the server.
    class ConfigOutbox
      Contract = UnioContracts::McpServerConfigV1

      def initialize(correlation_id: -> { Current.correlation_id })
        @correlation_id = correlation_id
      end

      def enqueue_config(server)
        snapshot = Contract.new(
          server_id: server.id, tenant_id: server.tenant_id, config_version: server.config_version,
          removed: server.deleted?, enabled: !server.disabled? && !server.deleted?, name: server.name,
          transport: server.transport, hosting_mode: server.hosting_mode, environment: server.environment,
          endpoint: server.endpoint, command: server.command, arguments: server.arguments.to_a,
          connect_timeout_seconds: server.connect_timeout_seconds, max_retries: server.max_retries,
          credential_secret_ref: server.credential_secret_ref)

        OutboxMessageRecord.insert!({
          id: SecureRandom.uuid, tenant_id: server.tenant_id, type: Contract.type_name, version: Contract.version,
          routing_key: Contract.routing_key, payload: snapshot.to_h,
          correlation_id: @correlation_id.call || SecureRandom.hex(16),
          trace_parent: UnioPlatform::Telemetry.trace_parent, occurred_at: Time.now.utc, attempts: 0 })
      end
    end
  end
end
