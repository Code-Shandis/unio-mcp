# frozen_string_literal: true

module UnioPlatform
  # Failure policy, shared by both planes:
  #  - bad signature / malformed / unsupported version / invalid content -> reject without requeue -> DLQ
  #  - transient failure (database etc.) -> nack with requeue -> redelivered up to the delivery limit, then DLQ
  #
  # The handler responds to +supports?(envelope)+ and +call(envelope)+, the latter returning an outcome label
  # and raising UnioContracts::InvalidMessage for content that can never be applied.
  class Consumer < ReconnectingService
    PREFETCH = 10

    def initialize(queue:, handler:, on_outcome: ->(_outcome, _type) { }, **options)
      super(**options)
      @queue = queue
      @handler = handler
      @on_outcome = on_outcome
      @config.require_signing_key!
    end

    def name = "Consumer(#{@queue})"

    private

    def session(channel)
      channel.prefetch(PREFETCH)
      channel.queue(@queue, passive: true).subscribe(manual_ack: true) do |delivery, properties, body|
        handle(channel, delivery.delivery_tag, properties, body)
      end
      established
      until pause(0.25)
        break unless channel.open? && channel.connection.open?
      end
    end

    def handle(channel, tag, properties, body)
      signature = properties.headers && properties.headers[Signer::HEADER]
      return reject(channel, tag, "bad_signature") unless Signer.verify(body, signature, @config.signing_key)

      envelope = UnioContracts::Envelope.parse(body)
      return reject(channel, tag, "unsupported") unless envelope && @handler.supports?(envelope)

      begin
        outcome = wrap { @handler.call(envelope) }
      rescue UnioContracts::InvalidMessage => e
        logger.warn("#{name}: invalid content in #{envelope.message_id}: #{e.message}")
        return reject(channel, tag, "invalid", envelope.type)
      end

      @on_outcome.call(outcome, envelope.type)
      logger.debug("#{name}: #{outcome} #{envelope.type} #{envelope.message_id} (correlation #{envelope.correlation_id})")
      channel.ack(tag)
    rescue StandardError => e
      logger.error("#{name}: transient failure, requeueing: #{e.class}: #{e.message}")
      @on_outcome.call("transient_error", nil)
      requeue(channel, tag)
    end

    def reject(channel, tag, outcome, type = nil)
      logger.warn("#{name}: rejected to the dead-letter queue (#{outcome})")
      @on_outcome.call(outcome, type)
      channel.reject(tag, false)
    end

    def requeue(channel, tag)
      channel.nack(tag, false, true)
    rescue StandardError
      nil # channel gone: the broker redelivers
    end
  end
end
