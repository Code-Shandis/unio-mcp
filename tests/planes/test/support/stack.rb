# frozen_string_literal: true

# Black-box harness: the three backend processes are started exactly as in production (own OS process, own database
# role, own environment) and observed only through HTTP, the broker and an administrative database connection.
require "json"
require "net/http"
require "securerandom"
require "socket"
require "bundler"
require "pg"
require "jwt"
require "unio_contracts"
require "unio_platform"

BACKEND = File.expand_path("../../../../src/backend", __dir__)
require File.join(BACKEND, "runtime/test/support/fixtures")

# Forwards to the broker and can be taken down to simulate an outage that affects only the processes using it.
class BrokerProxy
  attr_reader :port

  def initialize(target_host, target_port)
    @target = [ target_host, target_port ]
    @sockets = []
    @lock = Mutex.new
    @port = 0
    up!
  end

  def up!
    @server = TCPServer.new("127.0.0.1", @port)
    @port = @server.addr[1]
    @acceptor = Thread.new(@server) do |server|
      loop do
        client = server.accept
        upstream = TCPSocket.new(*@target)
        @lock.synchronize { @sockets.push(client, upstream) }
        pump(client, upstream)
        pump(upstream, client)
      end
    rescue IOError, SystemCallError
      nil # closed by down!
    end
  end

  def down!
    @server.close
    @acceptor.join
    @lock.synchronize { @sockets.each { |s| s.close rescue nil }.clear }
  end

  private

  def pump(from, to)
    Thread.new do
      loop { to.write(from.readpartial(16_384)) }
    rescue IOError, SystemCallError
      [ from, to ].each { |s| s.close rescue nil }
    end
  end
end

module Stack
  ENV_BASE = ENV.to_h.slice(*%w[PATH HOME LANG GEM_HOME BUNDLE_APP_CONFIG BUNDLE_PATH RABBITMQ_HOST RABBITMQ_USER
                                RABBITMQ_PASSWORD MESSAGE_SIGNING_KEY JWT_SIGNING_KEY REDIS_URL DB_HOST]).freeze

  class App
    attr_reader :port

    def initialize(kind, overrides = {})
      @kind = kind
      @port = TCPServer.open("127.0.0.1", 0) { |s| s.addr[1] }
      directory = File.join(BACKEND, kind == :runtime ? "runtime" : "control")
      command = { api: [ "puma", "-p", @port.to_s ], workers: %w[ruby bin/workers], runtime: %w[ruby bin/runtime] }.fetch(kind)
      @log = "/tmp/unio-planes-#{kind}-#{@port}.log"
      env = ENV_BASE.merge(environment(kind)).merge(overrides).merge(
        "BUNDLE_GEMFILE" => File.join(directory, "Gemfile"), "PORT" => @port.to_s)
      @pid = Bundler.with_unbundled_env do
        Process.spawn(env, "bundle", "exec", *command, chdir: directory, unsetenv_others: true, out: @log, err: %i[child out])
      end
      wait_until_live
    end

    def stop
      return unless @pid

      Process.kill("TERM", @pid)
      Process.wait(@pid)
      @pid = nil
    end

    def log = File.read(@log)

    private

    def environment(kind)
      if kind == :runtime
        { "DB_USER" => "unio_runtime", "DB_PASSWORD" => ENV.fetch("DB_RUNTIME_PASSWORD"),
          "GATEWAY_ALLOW_PRIVATE_NETWORKS" => "true", "GATEWAY_PROBE_INTERVAL_SECONDS" => "5" }
      else
        { "DB_USER" => "unio_app", "DB_PASSWORD" => ENV.fetch("DB_APP_PASSWORD"),
          "UNIO_ENVIRONMENT" => "Testing", "EGRESS_ALLOW_PRIVATE_NETWORKS" => "true" }
      end
    end

    def wait_until_live
      Stack.eventually("#{@kind} to start:\n#{File.exist?(@log) ? File.read(@log).lines.last(20).join : ''}", seconds: 60) do
        Net::HTTP.get_response(URI("http://127.0.0.1:#{@port}/health/live")).is_a?(Net::HTTPSuccess)
      rescue SystemCallError, IOError
        false
      end
    end
  end

  module_function

  def eventually(what, seconds: 30)
    deadline = Process.clock_gettime(Process::CLOCK_MONOTONIC) + seconds
    loop do
      value = yield
      return value if value
      raise "Timed out waiting for #{what}" if Process.clock_gettime(Process::CLOCK_MONOTONIC) > deadline

      sleep 0.2
    end
  end

  def database
    @database ||= PG.connect(host: ENV.fetch("DB_HOST"), dbname: "unio", user: "unio_admin", password: ENV.fetch("DB_ADMIN_PASSWORD"))
  end

  def sql(statement, params = []) = database.exec_params(statement, params).to_a

  def broker
    @broker ||= begin
      connection = UnioPlatform::Rabbit.connect(UnioPlatform::MessagingConfig.from_env(UnioPlatform::Env.new))
      UnioPlatform::Rabbit.declare(connection.create_channel)
      connection
    end
  end

  def channel = @channel && @channel.open? ? @channel : (@channel = broker.create_channel)

  def queue_depth(name) = channel.queue(name, passive: true).message_count

  def reset!
    t = UnioContracts::Topology
    [ t::MCP_CONFIG_QUEUE, t::MCP_CONFIG_DLQ, t::RUNTIME_EVENTS_QUEUE, t::RUNTIME_EVENTS_DLQ ].each { |q| channel.queue(q, passive: true).purge }
    sql(<<~SQL)
      TRUNCATE mcp_server, outbox_message, control_inbox_message, runtime_server_state, runtime_worker,
        runtime_server_health, runtime_server_catalog, runtime.inbox_message, runtime.mcp_server_config,
        runtime.outbox_message, runtime.mcp_server_health, runtime.mcp_server_catalog
    SQL
  end
end
