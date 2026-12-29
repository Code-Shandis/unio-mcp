# frozen_string_literal: true

require "puma"
require "puma/server"

module UnioPlatform
  # Runs background services plus their ops endpoint until SIGTERM/SIGINT.
  class Supervisor
    def initialize(services:, health:, port:)
      @services = services
      @health = health
      @port = port
    end

    def run
      reader, writer = IO.pipe
      %w[INT TERM].each { |signal| Signal.trap(signal) { writer.puts(signal) } }

      server = Puma::Server.new(Metrics::HttpMiddleware.new(OpsApp.new(@health)), nil, min_threads: 1, max_threads: 4)
      server.add_tcp_listener("0.0.0.0", @port)
      server.run
      @services.each(&:start)
      UnioPlatform.logger.info("Started #{@services.map(&:name).join(', ')}; ops endpoint on :#{@port}")

      reader.gets
      UnioPlatform.logger.info("Shutting down")
      @services.map { |s| Thread.new { s.stop } }.each(&:join)
      server.stop(true)
    end
  end
end
