# frozen_string_literal: true

module UseCases
  # At startup, re-acknowledge every configuration the runtime holds. Heals acknowledgements that were lost and
  # covers configuration applied before acknowledgements existed. Safe to repeat: Control's version-guarded
  # upsert ignores anything it already knows.
  class ReacknowledgeConfigs
    def initialize(store:, identity:, clock:)
      @store = store
      @identity = identity
      @clock = clock
    end

    def call
      now = @clock.call
      correlation_id = "reconcile-#{@identity.instance_id.delete('-')}"
      @store.transaction do
        held = @store.held_versions
        held.each do |server_id, tenant_id, version|
          @store.enqueue(
            UnioContracts::McpServerConfigAckV1.new(
              server_id: server_id, tenant_id: tenant_id, config_version: version,
              outcome: UnioContracts::McpServerConfigAckV1::APPLIED,
              runtime_instance_id: @identity.instance_id, acked_at: now),
            correlation_id: correlation_id)
        end
        held.size
      end
    end
  end
end
