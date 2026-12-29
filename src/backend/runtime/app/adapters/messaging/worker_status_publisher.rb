# frozen_string_literal: true

module Adapters
  module Messaging
    # Worker registration + liveness (the first message is the registration). Latest-wins telemetry, so it is
    # deliberately NOT outboxed: if the broker is down we skip a beat rather than queue stale ones.
    class WorkerStatusPublisher < UnioPlatform::ReconnectingService
      INTERVAL = 10
      Contract = UnioContracts::WorkerStatusV1

      def initialize(identity:, store:, consumer:, interval: INTERVAL, **options)
        super(**options)
        @identity = identity
        @store = store
        @consumer = consumer
        @interval = interval
        @config.require_signing_key!
      end

      private

      def session(channel)
        publisher = UnioPlatform::Publisher.new(
          channel, exchange: UnioContracts::Topology::RUNTIME_EXCHANGE, signing_key: @config.signing_key)
        established
        loop do
          publisher.publish(envelope, routing_key: Contract.routing_key)
          break if pause(@interval)
        end
      end

      def envelope
        now = Time.now.utc
        status = Contract.new(
          instance_id: @identity.instance_id, role: @identity.role, build_version: @identity.build_version,
          started_at: @identity.started_at, reported_at: now, broker_connected: @consumer.connected?,
          configured_servers: configured_servers)
        UnioContracts::Envelope.new(
          message_id: SecureRandom.uuid, type: Contract.type_name, version: Contract.version,
          tenant_id: UnioContracts::Envelope::NIL_TENANT, correlation_id: @identity.instance_id.delete("-"),
          trace_parent: nil, occurred_at: now, payload: status.to_h)
      end

      def configured_servers
        wrap { @store.configured_count }
      rescue StandardError => e
        logger.warn("Could not count configured servers for the status report: #{e.message}")
        0
      end
    end
  end
end
