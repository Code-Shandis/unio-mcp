# frozen_string_literal: true

module UnioPlatform
  module Rabbit
    Topology = UnioContracts::Topology
    Types = UnioContracts::MessageTypes

    module_function

    def connect(config)
      # Recovery is owned by ReconnectingService, so a broken connection is replaced as a whole.
      connection = Bunny.new(
        host: config.host, port: config.port, user: config.user, password: config.password, vhost: config.vhost,
        automatically_recover: false, connection_timeout: 5, continuation_timeout: 10_000, heartbeat: 30,
        logger: Logger.new(IO::NULL)
      )
      connection.start
      connection
    end

    # Idempotent. Called by BOTH planes so the durable queues exist before the first message is published
    # (a topic exchange silently drops messages that match no queue).
    # Quorum queue + delivery limit: transient failures are redelivered, then dead-lettered instead of looping.
    def declare(channel)
      channel.topic(Topology::CONTROL_EXCHANGE, durable: true)
      channel.topic(Topology::RUNTIME_EXCHANGE, durable: true)
      channel.direct(Topology::RUNTIME_DLX, durable: true)
      channel.direct(Topology::CONTROL_DLX, durable: true)

      queue_with_dlq(channel, Topology::MCP_CONFIG_QUEUE, Topology::MCP_CONFIG_DLQ, Topology::RUNTIME_DLX)
        .bind(Topology::CONTROL_EXCHANGE, routing_key: "#{Types::MCP_SERVER_CONFIG}.#")

      events = queue_with_dlq(channel, Topology::RUNTIME_EVENTS_QUEUE, Topology::RUNTIME_EVENTS_DLQ, Topology::CONTROL_DLX)
      [ Types::MCP_SERVER_CONFIG_ACK, Types::WORKER_STATUS, Types::MCP_SERVER_HEALTH, Types::MCP_SERVER_CATALOG ].each do |type|
        events.bind(Topology::RUNTIME_EXCHANGE, routing_key: "#{type}.#")
      end
    end

    def queue_with_dlq(channel, name, dlq_name, dlx)
      channel.queue(dlq_name, durable: true, arguments: { "x-queue-type" => "quorum" }).bind(dlx, routing_key: name)
      channel.queue(name, durable: true, arguments: {
        "x-queue-type" => "quorum",
        "x-dead-letter-exchange" => dlx,
        "x-dead-letter-routing-key" => name,
        "x-delivery-limit" => Topology::MAX_DELIVERY_ATTEMPTS
      })
    end
  end
end
