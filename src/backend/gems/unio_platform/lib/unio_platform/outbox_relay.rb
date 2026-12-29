# frozen_string_literal: true

module UnioPlatform
  # Drains a transactional outbox to the broker. At-least-once: a crash between confirm and mark leaves the row
  # to be republished with the SAME message id, which the consuming inbox deduplicates. While the broker is down
  # rows simply accumulate.
  #
  # +model+ is an ActiveRecord class with id, tenant_id, type, version, routing_key, payload, correlation_id,
  # occurred_at, published_at, attempts and last_error (trace_parent optional).
  class OutboxRelay < ReconnectingService
    BATCH = 50
    IDLE = 0.5

    def initialize(model:, exchange:, **options)
      super(**options)
      @model = model
      @exchange = exchange
      @config.require_signing_key!
    end

    def name = "OutboxRelay(#{@exchange})"

    # Publishes one batch and returns its size. Concurrent relays skip each other's locked rows.
    def drain_once(publisher)
      failure = nil
      count = @model.transaction do
        rows = @model.where(published_at: nil).order(:occurred_at, :id).limit(BATCH).lock("FOR UPDATE SKIP LOCKED").to_a
        rows.each do |row|
          publisher.publish(envelope(row), routing_key: row.routing_key, headers: { "traceparent" => row.try(:trace_parent) })
          row.update_columns(published_at: Time.now.utc)
        rescue StandardError => e
          # Record why, commit what was already published, then reconnect. Order of the rest is preserved.
          row.update_columns(attempts: row.attempts + 1, last_error: e.message.to_s[0, 500])
          failure = e
          break
        end
        rows.size
      end
      raise failure if failure

      count
    end

    private

    def session(channel)
      publisher = Publisher.new(channel, exchange: @exchange, signing_key: @config.signing_key)
      established
      until stopping?
        sent = wrap { drain_once(publisher) }
        pause(IDLE) if sent.zero?
      end
    end

    def envelope(row)
      UnioContracts::Envelope.new(
        message_id: row.id, type: row.type, version: row.version, tenant_id: row.tenant_id,
        correlation_id: row.correlation_id, trace_parent: row.try(:trace_parent),
        occurred_at: row.occurred_at, payload: row.payload)
    end
  end
end
