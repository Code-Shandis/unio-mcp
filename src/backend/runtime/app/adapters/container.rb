# frozen_string_literal: true

module Adapters
  # Composition root of the Runtime plane.
  class Container
    attr_reader :env

    def initialize(env = UnioPlatform::Env.new)
      @env = env
    end

    def clock = -> { Time.now.utc }
    def identity = @identity ||= Domain::RuntimeIdentity.generate
    def store = @store ||= Persistence::RuntimeStore.new
    def gateway_options = @gateway_options ||= Gateway::Options.from_env(env)
    def prober = @prober ||= Gateway::Prober.new(gateway_options)
    def messaging_config = @messaging_config ||= UnioPlatform::MessagingConfig.from_env(env)
    def executor = ->(&work) { Rails.application.executor.wrap(&work) }

    def apply_server_config = UseCases::ApplyServerConfig.new(store:, identity:, clock:)
    def reacknowledge_configs = UseCases::ReacknowledgeConfigs.new(store:, identity:, clock:)

    def probe_cycle(options = gateway_options, prober: self.prober)
      probes = UnioPlatform::Metrics.counter(:unio_runtime_probes_total, "MCP probes by status", labels: [ :status ])
      latency = UnioPlatform::Metrics.histogram(:unio_runtime_probe_duration_ms, "MCP probe duration",
        buckets: [ 5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000, 10_000, 30_000 ])

      UseCases::RunProbeCycle.new(
        store:, prober:, clock:, wrap: executor, stdio_interval: [ options.stdio_probe_interval_minutes, 1 ].max * 60,
        on_probe: lambda { |result|
          probes.increment(labels: { status: result.status })
          latency.observe(result.latency_ms)
        })
    end

    def config_consumer
      @config_consumer ||= begin
        messages = UnioPlatform::Metrics.counter(:unio_runtime_config_messages_total, "Config messages by outcome", labels: [ :outcome ])
        UnioPlatform::Consumer.new(
          config: messaging_config, queue: UnioContracts::Topology::MCP_CONFIG_QUEUE,
          handler: Messaging::ConfigHandler.new(apply: apply_server_config),
          on_outcome: ->(outcome, _type) { messages.increment(labels: { outcome: outcome }) }, wrap: executor)
      end
    end

    def outbox_relay
      UnioPlatform::OutboxRelay.new(
        config: messaging_config, model: OutboxRecord, exchange: UnioContracts::Topology::RUNTIME_EXCHANGE, wrap: executor)
    end

    def services
      [
        config_consumer,
        outbox_relay,
        Messaging::StartupReconciler.new(reacknowledge: reacknowledge_configs, wrap: executor),
        Messaging::WorkerStatusPublisher.new(config: messaging_config, identity:, store:, consumer: config_consumer, wrap: executor),
        Messaging::HealthProbeWorker.new(cycle: probe_cycle, interval: gateway_options.probe_interval_seconds, wrap: executor),
        Messaging::Retention.new(options: UnioPlatform::RetentionOptions.from_env(env), wrap: executor),
        UnioPlatform::OutboxSampler.new(model: OutboxRecord, prefix: "unio_runtime", wrap: executor)
      ]
    end

    # A broker outage is Degraded: the runtime keeps executing from persisted configuration.
    def health
      UnioPlatform::Health.new
        .add("runtime-db") { ApplicationRecord.with_connection { |c| c.select_value("SELECT 1") == 1 } }
        .add("config-consumer", critical: false) { config_consumer.connected? }
    end
  end
end
