# frozen_string_literal: true

module Adapters
  module Persistence
    # The runtime's persistence port: configuration read model, inbox, outbox, health and catalog.
    class RuntimeStore
      PROBED_TRANSPORTS = %w[StreamableHttp Stdio].freeze

      def transaction(&block) = ApplicationRecord.transaction(&block)

      def first_delivery?(message_id, type)
        InboxRecord.insert_all([ { message_id: message_id, type: type[0, 100], processed_at: Time.now.utc } ]).length == 1
      end

      def find_config(server_id) = ServerConfigRecord.lock.find_by(server_id: server_id)

      def save_config(config, received_at:)
        attributes = UnioContracts::McpServerConfigV1.fields.to_h { |f| [ f.name, config.public_send(f.name) ] }
        ServerConfigRecord.upsert(attributes.merge(received_at: received_at), unique_by: :server_id)
      end

      def held_versions = ServerConfigRecord.pluck(:server_id, :tenant_id, :config_version)
      def configured_count = ServerConfigRecord.where(removed: false).count

      # Queues a contract message for Control (transactional outbox).
      def enqueue(message, correlation_id: SecureRandom.hex(16))
        OutboxRecord.insert!({
          id: SecureRandom.uuid, tenant_id: message.tenant_id, type: message.class.type_name, version: message.class.version,
          routing_key: message.class.routing_key, payload: message.to_h, correlation_id: correlation_id[0, 100],
          occurred_at: Time.now.utc, attempts: 0 })
      end

      def probe_targets
        ServerConfigRecord.where(enabled: true, removed: false, transport: PROBED_TRANSPORTS).to_a
      end

      def forget_all_except(server_ids)
        ServerHealthRecord.where.not(server_id: server_ids).delete_all
        ServerCatalogRecord.where.not(server_id: server_ids).delete_all
      end

      def find_health(server_id) = ServerHealthRecord.find_by(server_id: server_id)
      def find_catalog(server_id) = ServerCatalogRecord.find_by(server_id: server_id)

      def save_health(target, result, checked_at:, reported_at:)
        ServerHealthRecord.upsert(
          { server_id: target.server_id, tenant_id: target.tenant_id, config_version: target.config_version,
            status: result.status, error: result.error&.slice(0, 500), tool_count: result.tool_count,
            latency_ms: result.latency_ms, checked_at: checked_at, reported_at: reported_at },
          unique_by: :server_id)
      end

      def save_catalog(target, content, content_hash:, discovered_at:, reported_at:)
        ServerCatalogRecord.upsert(
          content.merge(
            server_id: target.server_id, tenant_id: target.tenant_id, config_version: target.config_version,
            content_hash: content_hash, discovered_at: discovered_at, reported_at: reported_at),
          unique_by: :server_id)
      end
    end
  end
end
