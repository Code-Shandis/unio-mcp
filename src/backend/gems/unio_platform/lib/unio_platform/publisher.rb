# frozen_string_literal: true

module UnioPlatform
  # Signed, persistent, mandatory publishing with publisher confirms.
  class Publisher
    class PublishFailed < StandardError; end

    def initialize(channel, exchange:, signing_key:)
      @channel = channel
      @signing_key = signing_key
      @returned = Concurrent::AtomicBoolean.new(false)
      @channel.confirm_select
      @exchange = @channel.topic(exchange, durable: true)
      @exchange.on_return { |*_| @returned.make_true }
    end

    def publish(envelope, routing_key:, headers: {})
      body = envelope.to_json
      @returned.make_false
      @exchange.publish(body,
        routing_key: routing_key, mandatory: true, persistent: true, content_type: "application/json",
        message_id: envelope.message_id, correlation_id: envelope.correlation_id, type: envelope.type,
        timestamp: envelope.occurred_at.to_i,
        headers: headers.compact.merge(Signer::HEADER => Signer.sign(body, @signing_key), "x-unio-version" => envelope.version))
      raise PublishFailed, "The broker did not confirm message #{envelope.message_id}." unless @channel.wait_for_confirms
      raise PublishFailed, "Message #{envelope.message_id} was returned as unroutable." if @returned.true?
    end
  end
end
