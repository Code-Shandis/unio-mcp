# frozen_string_literal: true

module UseCases
  # Idempotent, order-tolerant application of control-plane configuration: inbox row (dedupe by message id) +
  # version-guarded upsert + acknowledgement, in ONE transaction. Redelivery, duplicates and reordering can
  # therefore never corrupt or regress runtime state.
  class ApplyServerConfig
    def initialize(store:, identity:, clock:)
      @store = store
      @identity = identity
      @clock = clock
    end

    # "applied", "duplicate" or "stale".
    def call(envelope:, config:)
      if config.tenant_id != envelope.tenant_id
        raise UnioContracts::InvalidMessage, "Envelope tenant does not match payload tenant."
      end

      @store.transaction do
        next "duplicate" unless @store.first_delivery?(envelope.message_id, envelope.type)

        held = @store.find_config(config.server_id)
        # The tenant of an existing record must never change (defence against a forged or misrouted message).
        if held && held.tenant_id != config.tenant_id
          raise UnioContracts::InvalidMessage, "Tenant mismatch for existing server."
        end

        if held && held.config_version >= config.config_version
          # Still tell Control which version we hold, so it converges even if our earlier ack was lost.
          acknowledge(config, held.config_version, UnioContracts::McpServerConfigAckV1::STALE, envelope.correlation_id)
          next "stale"
        end

        @store.save_config(config, received_at: @clock.call)
        # Same transaction as the state change: an ack exists if and only if the configuration was applied.
        acknowledge(config, config.config_version, UnioContracts::McpServerConfigAckV1::APPLIED, envelope.correlation_id)
        "applied"
      end
    end

    private

    def acknowledge(config, held_version, outcome, correlation_id)
      @store.enqueue(
        UnioContracts::McpServerConfigAckV1.new(
          server_id: config.server_id, tenant_id: config.tenant_id, config_version: held_version, outcome: outcome,
          runtime_instance_id: @identity.instance_id, acked_at: @clock.call),
        correlation_id: correlation_id)
    end
  end
end
