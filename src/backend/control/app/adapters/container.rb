# frozen_string_literal: true

module Adapters
  # Composition root: the only place that knows which adapter implements which port.
  class Container
    attr_reader :env

    def initialize(env = UnioPlatform::Env.new)
      @env = env
    end

    def environment_name = env.string("UNIO_ENVIRONMENT", "Production")
    def development? = %w[Development Testing].include?(environment_name)
    def dev_tokens_enabled? = environment_name == "Development"

    # ---- ports ----
    def clock = -> { Time.now.utc }
    def repository = @repository ||= Persistence::McpServerRepository.new(outbox: Messaging::ConfigOutbox.new)
    def runtime_reader = @runtime_reader ||= Persistence::RuntimeStateReader.new
    def cache = @cache ||= Cache::RedisCache.new(url: env.string("REDIS_URL", "redis://localhost:6379/0"))

    def endpoint_guard
      @endpoint_guard ||= Security::EgressGuard.new(
        allow_private_networks: env.boolean("EGRESS_ALLOW_PRIVATE_NETWORKS"),
        allowed_hosts: env.list("EGRESS_ALLOWED_HOSTS"),
        allowed_ports: env.list("EGRESS_ALLOWED_PORTS"))
    end

    def tokens
      @tokens ||= Auth::JwtTokens.new(
        signing_key: env.string("JWT_SIGNING_KEY"),
        issuer: env.string("JWT_ISSUER", "unio"), audience: env.string("JWT_AUDIENCE", "unio-api"))
    end

    def rate_limit_per_minute = env.integer("RATE_LIMIT_PER_MINUTE", 600)

    # ---- use cases ----
    def register_server = UseCases::McpServers::Register.new(repository:, endpoint_guard:, clock:)
    def get_server = UseCases::McpServers::Get.new(repository:, cache:)
    def list_servers = UseCases::McpServers::List.new(repository:)
    def set_server_enabled = UseCases::McpServers::SetEnabled.new(repository:, cache:, clock:)
    def delete_server = UseCases::McpServers::Delete.new(repository:, cache:, clock:)
    def runtime_status = UseCases::Runtime::Status.new(reader: runtime_reader, clock:)
    def list_server_sync = UseCases::Runtime::ListServerSync.new(reader: runtime_reader, clock:)
    def server_catalog = UseCases::Runtime::ServerCatalog.new(repository:, reader: runtime_reader, clock:)

    def agent_packages = @agent_packages ||= Persistence::AgentPackageRepository.new
    def agent_signing_key = env.string("AGENT_PACKAGE_SIGNING_KEY")
    def agent_webhook
      Messaging::AgentWebhook.new(url: env.string("AGENT_WEBHOOK_URL"), secret: env.string("AGENT_WEBHOOK_SECRET"))
    end

    def submit_agent_package = UseCases::AgentPackages::Submit.new(repository: agent_packages, archive: Packaging::ZipArchive.new, clock:)
    def get_agent_package = UseCases::AgentPackages::Get.new(repository: agent_packages)
    def deploy_agent_package = UseCases::AgentPackages::Deploy.new(repository: agent_packages, webhook: agent_webhook, clock:)
    def approve_agent_deployment = UseCases::AgentPackages::ApproveDeployment.new(repository: agent_packages, webhook: agent_webhook, clock:)

    # ---- health ----
    def api_health
      UnioPlatform::Health.new
        .add("postgres") { ApplicationRecord.with_connection { |c| c.select_value("SELECT 1") == 1 } }
        # Redis is an optimisation: its outage degrades readiness but must not take the API out of rotation.
        .add("redis", critical: false) { cache.ping }
    end

    # ---- background processes (unio-control-workers) ----
    def messaging_config = UnioPlatform::MessagingConfig.from_env(env)
    def executor = ->(&work) { Rails.application.executor.wrap(&work) }

    def outbox_relay(config = messaging_config)
      UnioPlatform::OutboxRelay.new(
        config:, model: OutboxMessageRecord, exchange: UnioContracts::Topology::CONTROL_EXCHANGE, wrap: executor)
    end

    def runtime_events_consumer(config = messaging_config)
      events = UnioPlatform::Metrics.counter(:unio_control_runtime_events_total, "Runtime events by outcome", labels: %i[outcome type])
      UnioPlatform::Consumer.new(
        config:, queue: UnioContracts::Topology::RUNTIME_EVENTS_QUEUE, handler: Messaging::RuntimeEventsHandler.new,
        on_outcome: ->(outcome, type) { events.increment(labels: { outcome: outcome, type: type.to_s }) }, wrap: executor)
    end

    def retention = Messaging::Retention.new(options: UnioPlatform::RetentionOptions.from_env(env), wrap: executor)
    def outbox_sampler = UnioPlatform::OutboxSampler.new(model: OutboxMessageRecord, prefix: "unio_control", wrap: executor)

    def worker_services
      [ outbox_relay, runtime_events_consumer, retention, outbox_sampler, Messaging::Heartbeat.new ]
    end
  end
end
