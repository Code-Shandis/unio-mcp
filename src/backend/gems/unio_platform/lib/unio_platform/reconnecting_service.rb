# frozen_string_literal: true

module UnioPlatform
  # Holds a broker connection open for +session+, reconnecting with exponential backoff (1s..30s).
  # A broker outage therefore only delays work; it never takes the process down.
  class ReconnectingService < Service
    MAX_BACKOFF = 30

    def initialize(config:, **options)
      super(**options)
      @config = config
      @connected = Concurrent::AtomicBoolean.new(false)
    end

    def connected? = @connected.true?

    private

    def session(_channel) = raise(NotImplementedError)

    def established
      @connected.make_true
      @backoff = 1
      logger.info("#{name} connected")
    end

    def run
      @backoff = 1
      until stopping?
        connection = nil
        begin
          connection = Rabbit.connect(@config)
          channel = connection.create_channel
          Rabbit.declare(channel)
          session(channel)
          raise "Connection to the broker was lost." unless stopping?
        rescue StandardError => e
          break if stopping?

          logger.warn("#{name} failed; retrying in #{@backoff}s: #{e.class}: #{e.message}")
          pause(@backoff)
          @backoff = [ @backoff * 2, MAX_BACKOFF ].min
        ensure
          @connected.make_false
          close(connection)
        end
      end
    end

    def close(connection)
      connection&.close
    rescue StandardError => e
      logger.debug("#{name}: closing the broker connection failed: #{e.message}")
    end
  end
end
