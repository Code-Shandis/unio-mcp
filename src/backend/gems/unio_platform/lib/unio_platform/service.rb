# frozen_string_literal: true

module UnioPlatform
  # A long-running background loop on its own thread, stoppable at any wait point.
  class Service
    def initialize(wrap: ->(&work) { work.call })
      @wrap = wrap # e.g. the Rails executor, so database connections are returned to the pool
      @stop = Concurrent::Event.new
    end

    def name = self.class.name

    def start
      @stop.reset
      @thread = Thread.new do
        Thread.current.name = name
        run
      rescue StandardError => e
        logger.fatal("#{name} died: #{e.class}: #{e.message}\n#{e.backtrace&.first(10)&.join("\n")}")
      end
      self
    end

    def stop(timeout = 20)
      @stop.set
      return if @thread.nil? || @thread.join(timeout)

      logger.warn("#{name} did not stop in #{timeout}s; killing it")
      @thread.kill
    end

    def stopping? = @stop.set?

    private

    def logger = UnioPlatform.logger

    # Interruptible sleep. True when a stop was requested.
    def pause(seconds) = @stop.wait(seconds)

    def wrap(&work) = @wrap.call(&work)
  end
end
