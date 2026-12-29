# frozen_string_literal: true

module Adapters
  module Messaging
    # Applies Runtime -> Control events: inbox dedupe + guarded upsert in ONE transaction.
    # Control never calls the runtime: this is the only way runtime state reaches Control.
    class RuntimeEventsHandler
      C = UnioContracts
      CONTRACTS = [ C::McpServerConfigAckV1, C::WorkerStatusV1, C::McpServerHealthV1, C::McpServerCatalogV1 ]
        .to_h { |c| [ [ c.type_name, c.version ], c ] }.freeze

      def supports?(envelope) = CONTRACTS.key?([ envelope.type, envelope.version ])

      def call(envelope)
        message = CONTRACTS.fetch([ envelope.type, envelope.version ]).from_h(envelope.payload)

        case message
        when C::WorkerStatusV1 then ApplicationRecord.transaction { upsert_worker(message) }
        else apply_for_tenant(envelope, message)
        end
        "processed"
      end

      private

      def apply_for_tenant(envelope, message)
        if message.tenant_id != envelope.tenant_id || envelope.tenant_id == C::Envelope::NIL_TENANT
          raise C::InvalidMessage, "Envelope tenant does not match payload tenant."
        end
        check_limits(message)

        # Transaction-local tenant so RLS applies to (and WITH CHECK validates) this write.
        Persistence::TenantSession.with(envelope.tenant_id) do
          next unless first_delivery?(envelope)

          case message
          when C::McpServerConfigAckV1 then upsert_ack(message)
          when C::McpServerHealthV1 then upsert_health(message)
          when C::McpServerCatalogV1 then upsert_catalog(message)
          end
        end
      end

      # The sender caps lists, but Control never trusts that: oversized catalogs are invalid, not truncated silently.
      def check_limits(message)
        return unless message.is_a?(C::McpServerCatalogV1)

        lists = [ message.tools, message.resources, message.prompts ]
        raise C::InvalidMessage, "Catalog exceeds the item limit." if lists.any? { |l| l.size > C::McpServerCatalogV1::MAX_ITEMS }
      end

      def first_delivery?(envelope)
        execute(<<~SQL, id: envelope.message_id, type: envelope.type[0, 100]) == 1
          INSERT INTO control_inbox_message (message_id, type, processed_at) VALUES (:id, :type, now()) ON CONFLICT DO NOTHING
        SQL
      end

      # Version guarded: an older or duplicate ack can never regress what Control knows.
      def upsert_ack(ack)
        execute(<<~SQL, ack.class.fields.to_h { |f| [ f.name, ack.public_send(f.name) ] }.merge(outcome: ack.outcome[0, 20]))
          INSERT INTO runtime_server_state (server_id, tenant_id, acked_config_version, outcome, runtime_instance_id, acked_at)
          VALUES (:server_id, :tenant_id, :config_version, :outcome, :runtime_instance_id, :acked_at)
          ON CONFLICT (server_id) DO UPDATE SET acked_config_version = EXCLUDED.acked_config_version, outcome = EXCLUDED.outcome,
              runtime_instance_id = EXCLUDED.runtime_instance_id, acked_at = EXCLUDED.acked_at
          WHERE runtime_server_state.acked_config_version < EXCLUDED.acked_config_version
        SQL
      end

      # Latest probe wins; an older delayed message cannot overwrite a newer result.
      def upsert_health(h)
        execute(<<~SQL, server_id: h.server_id, tenant_id: h.tenant_id, config_version: h.config_version, status: h.status[0, 32], error: h.error&.slice(0, 500), tool_count: h.tool_count, latency_ms: h.latency_ms, checked_at: h.checked_at)
          INSERT INTO runtime_server_health (server_id, tenant_id, config_version, status, error, tool_count, latency_ms, checked_at, received_at)
          VALUES (:server_id, :tenant_id, :config_version, :status, :error, :tool_count, :latency_ms, :checked_at, now())
          ON CONFLICT (server_id) DO UPDATE SET config_version = EXCLUDED.config_version, status = EXCLUDED.status, error = EXCLUDED.error,
              tool_count = EXCLUDED.tool_count, latency_ms = EXCLUDED.latency_ms, checked_at = EXCLUDED.checked_at, received_at = now()
          WHERE runtime_server_health.checked_at <= EXCLUDED.checked_at
        SQL
      end

      def upsert_catalog(c)
        items = ->(list) { JSON.generate(list.map(&:to_h)) }
        execute(<<~SQL, server_id: c.server_id, tenant_id: c.tenant_id, config_version: c.config_version, protocol_version: c.protocol_version&.slice(0, 40), server_name: c.server_name&.slice(0, 200), server_version: c.server_version&.slice(0, 100), tools: items.(c.tools), resources: items.(c.resources), prompts: items.(c.prompts), discovered_at: c.discovered_at)
          INSERT INTO runtime_server_catalog (server_id, tenant_id, config_version, protocol_version, server_name, server_version, tools, resources, prompts, discovered_at, received_at)
          VALUES (:server_id, :tenant_id, :config_version, :protocol_version, :server_name, :server_version, CAST(:tools AS jsonb), CAST(:resources AS jsonb), CAST(:prompts AS jsonb), :discovered_at, now())
          ON CONFLICT (server_id) DO UPDATE SET config_version = EXCLUDED.config_version, protocol_version = EXCLUDED.protocol_version, server_name = EXCLUDED.server_name,
              server_version = EXCLUDED.server_version, tools = EXCLUDED.tools, resources = EXCLUDED.resources, prompts = EXCLUDED.prompts,
              discovered_at = EXCLUDED.discovered_at, received_at = now()
          WHERE runtime_server_catalog.discovered_at <= EXCLUDED.discovered_at
        SQL
      end

      # Platform-level (no tenant). last_seen_at uses Control's clock, never the worker's.
      def upsert_worker(s)
        raise C::InvalidMessage, "Missing worker instance id." if s.instance_id == C::Envelope::NIL_TENANT

        execute(<<~SQL, instance_id: s.instance_id, role: s.role[0, 50], build_version: s.build_version[0, 50], started_at: s.started_at, reported_at: s.reported_at, broker_connected: s.broker_connected, configured_servers: s.configured_servers)
          INSERT INTO runtime_worker (instance_id, role, build_version, started_at, reported_at, last_seen_at, broker_connected, configured_servers)
          VALUES (:instance_id, :role, :build_version, :started_at, :reported_at, now(), :broker_connected, :configured_servers)
          ON CONFLICT (instance_id) DO UPDATE SET role = EXCLUDED.role, build_version = EXCLUDED.build_version, reported_at = EXCLUDED.reported_at,
              last_seen_at = now(), broker_connected = EXCLUDED.broker_connected, configured_servers = EXCLUDED.configured_servers
          WHERE runtime_worker.reported_at <= EXCLUDED.reported_at
        SQL
      end

      # Number of affected rows.
      def execute(sql, binds)
        ApplicationRecord.connection.exec_update(ApplicationRecord.sanitize_sql_array([ sql, binds ]))
      end
    end
  end
end
