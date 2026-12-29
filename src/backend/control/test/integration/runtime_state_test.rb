# frozen_string_literal: true

require "test_helper"
require "support/api_helpers"

# What Control does with the messages the runtime sends, and how the API shows it.
class RuntimeStateTest < ActionDispatch::IntegrationTest
  include ApiHelpers

  C = UnioContracts

  def handler = Adapters::Messaging::RuntimeEventsHandler.new

  def envelope(message, tenant_id: message.try(:tenant_id) || C::Envelope::NIL_TENANT, id: SecureRandom.uuid)
    C::Envelope.new(message_id: id, type: message.class.type_name, version: message.class.version, tenant_id: tenant_id,
      correlation_id: "test", trace_parent: nil, occurred_at: Time.now.utc, payload: message.to_h)
  end

  def deliver(message, **options) = handler.call(envelope(message, **options))

  def ack(id, version, tenant_id: tenant)
    C::McpServerConfigAckV1.new(server_id: id, tenant_id: tenant_id, config_version: version, outcome: "applied",
      runtime_instance_id: SecureRandom.uuid, acked_at: Time.now.utc)
  end

  def health(id, status, checked_at:, tenant_id: tenant)
    C::McpServerHealthV1.new(server_id: id, tenant_id: tenant_id, config_version: 1, status: status, error: nil,
      tool_count: 2, latency_ms: 5, checked_at: checked_at)
  end

  def catalog(id, names, discovered_at:, tenant_id: tenant)
    C::McpServerCatalogV1.new(server_id: id, tenant_id: tenant_id, config_version: 1, protocol_version: "2025-11-25",
      server_name: "s", server_version: "1", tools: names.map { |n| C::CatalogItem.new(name: n, description: nil) },
      resources: [], prompts: [], discovered_at: discovered_at)
  end

  def server_row(headers = bearer)
    get "/api/v1/runtime/servers", headers: headers
    response.parsed_body.first
  end

  test "a server is pending until the current version is acknowledged; older acks never regress" do
    id = register["id"]
    assert_equal "Pending", server_row["syncState"]
    assert_equal "unknown", server_row["health"]

    post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
    deliver ack(id, 1)
    assert_equal [ "Pending", 1 ], server_row.values_at("syncState", "ackedConfigVersion")
    deliver ack(id, 2)
    assert_equal "InSync", server_row["syncState"]
    deliver ack(id, 1)
    assert_equal 2, server_row["ackedConfigVersion"]

    get "/api/v1/runtime/status", headers: bearer
    assert_equal [ 1, 1, 0 ], response.parsed_body.values_at("serversTotal", "serversInSync", "serversPending")
  end

  test "duplicate deliveries are applied once" do
    id = register["id"]
    message = envelope(ack(id, 1))
    handler.call(message)
    handler.call(message)
    assert_equal 1, ControlInboxRecord.where(message_id: message.message_id).count
  end

  test "health is tenant isolated, latest probe wins and silence becomes stale" do
    id = register["id"]
    deliver health(id, "healthy", checked_at: Time.now.utc)
    deliver health(id, "unreachable", checked_at: Time.now.utc - 60)
    assert_equal [ "healthy", 2 ], server_row.values_at("health", "toolCount")

    other = SecureRandom.uuid
    assert_nil server_row(bearer(token(tenant: other)))

    deliver health(id, "healthy", checked_at: Time.now.utc) # newer
    Adapters::Persistence::TenantSession.with(tenant) { RuntimeServerHealthRecord.where(server_id: id).update_all(checked_at: Time.now.utc - 3600) }
    assert_equal "stale", server_row["health"]
  end

  test "catalog reaches control, is tenant isolated and older reports never win" do
    id = register["id"]
    get "/api/v1/runtime/servers/#{id}/catalog", headers: bearer
    assert_equal false, response.parsed_body["discovered"]

    deliver catalog(id, %w[new], discovered_at: Time.now.utc)
    deliver catalog(id, %w[old], discovered_at: Time.now.utc - 60)
    get "/api/v1/runtime/servers/#{id}/catalog", headers: bearer
    assert_equal [ "new" ], response.parsed_body["tools"].map { |t| t["name"] }
    assert_equal false, response.parsed_body["stale"]

    get "/api/v1/runtime/servers/#{id}/catalog", headers: bearer(token(tenant: SecureRandom.uuid))
    assert_response :not_found
  end

  test "a catalog over the item limit is rejected, not stored" do
    id = register["id"]
    oversized = catalog(id, Array.new(201) { |i| "t#{i}" }, discovered_at: Time.now.utc)
    assert_raises(C::InvalidMessage) { deliver oversized }
    get "/api/v1/runtime/servers/#{id}/catalog", headers: bearer
    assert_equal false, response.parsed_body["discovered"]
  end

  test "messages whose envelope tenant does not match the payload are refused" do
    id = register["id"]
    assert_raises(C::InvalidMessage) { deliver ack(id, 1), tenant_id: SecureRandom.uuid }
    assert_raises(C::InvalidMessage) { deliver ack(id, 1, tenant_id: C::Envelope::NIL_TENANT) }
  end

  test "a worker registers and is reported online without exposing its id" do
    status = C::WorkerStatusV1.new(instance_id: SecureRandom.uuid, role: "config-consumer", build_version: "1",
      started_at: Time.now.utc, reported_at: Time.now.utc, broker_connected: true, configured_servers: 0)
    deliver status
    get "/api/v1/runtime/status", headers: bearer
    assert_operator response.parsed_body["workersOnline"], :>=, 1
    refute_includes response.body, status.instance_id
  end

  test "retention prunes only old published outbox, old inbox and dead workers" do
    old = Time.now.utc - (400 * 86_400)
    row = lambda do |published_at|
      id = SecureRandom.uuid
      OutboxMessageRecord.insert!({ id: id, tenant_id: tenant, type: "t", version: 1, routing_key: "t.v1", payload: {},
                                    correlation_id: "c", occurred_at: old, published_at: published_at, attempts: 0 })
      id
    end
    published_old = row.call(old)
    published_new = row.call(Time.now.utc)
    unpublished_old = row.call(nil)
    old_inbox = SecureRandom.uuid
    ControlInboxRecord.insert!({ message_id: old_inbox, type: "t", processed_at: old })

    options = UnioPlatform::RetentionOptions.from_env(UnioPlatform::Env.new({}))
    Adapters::Messaging::Retention.new(options: options).run_once

    assert_equal [ published_new, unpublished_old ].sort,
      OutboxMessageRecord.where(id: [ published_old, published_new, unpublished_old ]).pluck(:id).sort
    assert_nil ControlInboxRecord.find_by(message_id: old_inbox)
  ensure
    OutboxMessageRecord.where(tenant_id: tenant).delete_all
  end

  test "outbox gauges report backlog and age of the oldest unpublished message" do
    OutboxMessageRecord.where(published_at: nil).update_all(published_at: Time.now.utc)
    OutboxMessageRecord.insert!({ id: SecureRandom.uuid, tenant_id: tenant, type: "t", version: 1, routing_key: "t.v1",
                                  payload: {}, correlation_id: "c", occurred_at: Time.now.utc - 120, attempts: 0 })
    pending, age = UnioPlatform::OutboxSampler.new(model: OutboxMessageRecord, prefix: "unio_control").run_once
    assert_equal 1, pending
    assert_in_delta 120, age, 10
  ensure
    OutboxMessageRecord.where(tenant_id: tenant).delete_all
  end
end
