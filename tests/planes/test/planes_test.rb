# frozen_string_literal: true

require "minitest/autorun"
require "support/stack"
require File.join(BACKEND, "runtime/test/support/mcp_http_server")

class PlanesTest < Minitest::Test
  include Fixtures

  T = UnioContracts::Topology

  def setup
    Stack.reset!
    @apps = []
    @tenant = SecureRandom.uuid
    @cleanup = []
  end

  def teardown
    @apps.reverse_each(&:stop)
    @cleanup.reverse_each(&:call)
  end

  # ---- helpers ----

  def start(kind, overrides = {}) = Stack::App.new(kind, overrides).tap { |a| @apps << a }

  def request(api, method, path, body = nil, tenant: @tenant)
    token = JWT.encode({ sub: "t", tid: tenant, iss: "unio", aud: "unio-api", exp: Time.now.to_i + 600 },
      ENV.fetch("JWT_SIGNING_KEY"), "HS256")
    headers = { "Authorization" => "Bearer #{token}", "Content-Type" => "application/json" }
    response = Net::HTTP.start("127.0.0.1", api.port) { |h| h.send_request(method, path, body && JSON.generate(body), headers) }
    [ response.code.to_i, response.body.to_s.empty? ? nil : JSON.parse(response.body) ]
  end

  def register(api, endpoint: "http://127.0.0.1:9/mcp")
    status, body = request(api, "POST", "/api/v1/mcp-servers",
      { name: "s-#{SecureRandom.hex(4)}", transport: "StreamableHttp", environment: "Development", endpoint: endpoint })
    assert_equal 201, status, body.inspect
    body["id"]
  end

  def server_state(api, id) = request(api, "GET", "/api/v1/runtime/servers").last.find { |s| s["serverId"] == id }

  def held(id) = Stack.sql("SELECT * FROM runtime.mcp_server_config WHERE server_id = $1", [ id ]).first

  def publish(config, key: ENV.fetch("MESSAGE_SIGNING_KEY"), version: 1, body: nil)
    envelope = UnioContracts::Envelope.new(message_id: SecureRandom.uuid, type: "mcp-server.config", version: version,
      tenant_id: config.tenant_id, correlation_id: "test", trace_parent: nil, occurred_at: Time.now.utc, payload: config.to_h)
    body ||= envelope.to_json
    exchange = Stack.channel.topic(T::CONTROL_EXCHANGE, durable: true)
    headers = key ? { UnioPlatform::Signer::HEADER => UnioPlatform::Signer.sign(body, key) } : {}
    exchange.publish(body, routing_key: "mcp-server.config.v#{version}", headers: headers, persistent: true)
  end

  # ---- scenarios ----

  def test_a_change_flows_to_the_runtime_and_its_state_flows_back
    mcp = McpHttpServer.new
    @cleanup << -> { mcp.stop }
    api = start(:api)
    start(:workers)
    start(:runtime)

    id = register(api, endpoint: mcp.url)
    state = Stack.eventually("health to reach Control") { (s = server_state(api, id)) && s["health"] == "healthy" && s }
    assert_equal "InSync", state["syncState"]
    assert_equal 2, state["toolCount"]

    catalog = Stack.eventually("the catalog") { (c = request(api, "GET", "/api/v1/runtime/servers/#{id}/catalog").last)["discovered"] && c }
    assert_equal %w[echo env], catalog["tools"].map { |t| t["name"] }
    assert_equal 404, request(api, "GET", "/api/v1/runtime/servers/#{id}/catalog", tenant: SecureRandom.uuid).first

    status = request(api, "GET", "/api/v1/runtime/status").last
    assert_equal 1, status["workersOnline"]
    assert_equal [ 1, 1, 0 ], status.values_at("serversTotal", "serversInSync", "serversPending")

    assert_equal 204, request(api, "DELETE", "/api/v1/mcp-servers/#{id}").first
    Stack.eventually("removal in the runtime") { held(id)["removed"] == "t" }
    Stack.eventually("health rows to be dropped") { Stack.sql("SELECT 1 FROM runtime.mcp_server_health").empty? }
  end

  def test_a_server_stays_pending_while_the_runtime_is_down_and_converges_when_it_returns
    api = start(:api)
    start(:workers)
    id = register(api)
    Stack.eventually("the outbox to drain") { Stack.sql("SELECT 1 FROM outbox_message WHERE published_at IS NULL").empty? }
    assert_equal "Pending", server_state(api, id)["syncState"]

    start(:runtime)
    Stack.eventually("convergence") { server_state(api, id)["syncState"] == "InSync" }
  end

  def test_acknowledgements_wait_for_the_control_consumer_and_are_reissued_at_runtime_startup
    api = start(:api)
    workers = start(:workers)
    id = register(api)
    Stack.eventually("the outbox to drain") { Stack.sql("SELECT 1 FROM outbox_message WHERE published_at IS NULL").empty? }
    workers.stop

    runtime = start(:runtime)
    Stack.eventually("the runtime to apply") { held(id) }
    Stack.eventually("events to queue up") { Stack.queue_depth(T::RUNTIME_EVENTS_QUEUE).positive? }
    assert_equal "Pending", server_state(api, id)["syncState"]

    start(:workers)
    Stack.eventually("queued acks to be applied") { server_state(api, id)["syncState"] == "InSync" }

    runtime.stop
    Stack.sql("DELETE FROM runtime_server_state")
    start(:runtime)
    Stack.eventually("the startup re-acknowledgement") { server_state(api, id)["syncState"] == "InSync" }
  end

  def test_a_broker_outage_never_fails_the_api_and_the_outbox_drains_on_recovery
    proxy = BrokerProxy.new(ENV.fetch("RABBITMQ_HOST"), 5672)
    @cleanup << -> { proxy.down! }
    through_proxy = { "RABBITMQ_HOST" => "127.0.0.1", "RABBITMQ_PORT" => proxy.port.to_s }
    api = start(:api)
    start(:workers, through_proxy)
    start(:runtime)

    proxy.down!
    id = register(api)
    sleep 3
    refute held(id)
    assert_equal 1, Stack.sql("SELECT 1 FROM outbox_message WHERE published_at IS NULL").size

    proxy.up!
    Stack.eventually("delivery after recovery", seconds: 60) { server_state(api, id)["syncState"] == "InSync" }
  end

  def test_the_runtime_keeps_consuming_when_the_control_plane_is_gone
    runtime = start(:runtime)
    config = server_config(endpoint: "http://127.0.0.1:9/mcp")
    publish(config)
    Stack.eventually("apply without any control process") { held(config.server_id) }
    assert_includes runtime.log, "connected"
  end

  def test_tampered_unsigned_unsupported_and_malformed_messages_are_dead_lettered
    start(:runtime)
    forged = server_config
    publish(forged, key: "not-the-signing-key")
    publish(forged, key: nil)
    publish(forged, version: 99)
    publish(forged, body: "not json")

    Stack.eventually("four dead letters") { Stack.queue_depth(T::MCP_CONFIG_DLQ) == 4 }
    refute held(forged.server_id)
  end

  def test_transient_failures_are_retried_then_dead_lettered_and_the_runtime_recovers
    start(:runtime)
    Stack.sql("REVOKE INSERT ON runtime.inbox_message FROM unio_runtime")
    begin
      publish(server_config)
      Stack.eventually("the delivery limit to dead-letter it", seconds: 60) { Stack.queue_depth(T::MCP_CONFIG_DLQ) == 1 }
    ensure
      Stack.sql("GRANT INSERT ON runtime.inbox_message TO unio_runtime")
    end
    healthy = server_config
    publish(healthy)
    Stack.eventually("recovery") { held(healthy.server_id) }
  end

  def test_an_untrusted_acknowledgement_is_dead_lettered
    start(:workers)
    ack = UnioContracts::McpServerConfigAckV1.new(server_id: SecureRandom.uuid, tenant_id: SecureRandom.uuid,
      config_version: 1, outcome: "applied", runtime_instance_id: SecureRandom.uuid, acked_at: Time.now.utc)
    body = UnioContracts::Envelope.new(message_id: SecureRandom.uuid, type: ack.class.type_name, version: 1,
      tenant_id: SecureRandom.uuid, correlation_id: "test", trace_parent: nil, occurred_at: Time.now.utc, payload: ack.to_h).to_json
    Stack.channel.topic(T::RUNTIME_EXCHANGE, durable: true).publish(body, routing_key: ack.class.routing_key,
      headers: { UnioPlatform::Signer::HEADER => UnioPlatform::Signer.sign(body, ENV.fetch("MESSAGE_SIGNING_KEY")) })

    Stack.eventually("a dead letter") { Stack.queue_depth(T::RUNTIME_EVENTS_DLQ) == 1 }
    assert_empty Stack.sql("SELECT 1 FROM runtime_server_state")
  end
end
