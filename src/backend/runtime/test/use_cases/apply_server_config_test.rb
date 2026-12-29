# frozen_string_literal: true

require "test_helper"
require "support/fixtures"

class ApplyServerConfigTest < ActiveSupport::TestCase
  include Fixtures

  setup do
    wipe_runtime_tables
    @container = Adapters::Container.new
  end

  def envelope(config, tenant_id: config.tenant_id, id: SecureRandom.uuid)
    UnioContracts::Envelope.new(message_id: id, type: "mcp-server.config", version: 1, tenant_id: tenant_id,
      correlation_id: "c", trace_parent: nil, occurred_at: Time.now.utc, payload: config.to_h)
  end

  def apply(config, **options)
    Adapters::Messaging::ConfigHandler.new(apply: @container.apply_server_config).call(envelope(config, **options))
  end

  def acks = OutboxRecord.where(type: "mcp-server.config-ack").order(:occurred_at).map { |r| r.payload.values_at("configVersion", "outcome") }

  test "applies configuration and acknowledges it in the same transaction" do
    config = server_config
    assert_equal "applied", apply(config)
    assert_equal 1, ServerConfigRecord.find(config.server_id).config_version
    assert_equal [ [ 1, "applied" ] ], acks
  end

  test "duplicates and stale versions never corrupt state" do
    config = server_config(config_version: 3, name: "newest")
    id = SecureRandom.uuid
    apply(config, id: id)
    assert_equal "duplicate", apply(config, id: id)

    older = server_config(server_id: config.server_id, tenant_id: config.tenant_id, config_version: 2, name: "older")
    assert_equal "stale", apply(older)
    assert_equal "newest", ServerConfigRecord.find(config.server_id).name
    assert_equal [ [ 3, "applied" ], [ 3, "stale" ] ], acks
  end

  test "refuses a tenant mismatch and a change of tenant, leaving nothing behind" do
    config = server_config
    assert_raises(UnioContracts::InvalidMessage) { apply(config, tenant_id: SecureRandom.uuid) }
    apply(config)
    hijack = server_config(server_id: config.server_id, config_version: 9)
    assert_raises(UnioContracts::InvalidMessage) { apply(hijack) }
    assert_equal config.tenant_id, ServerConfigRecord.find(config.server_id).tenant_id
    assert_equal 1, InboxRecord.count
  end

  test "re-acknowledges every held configuration at startup" do
    apply(server_config(config_version: 4))
    OutboxRecord.delete_all
    assert_equal 1, @container.reacknowledge_configs.call
    assert_equal [ [ 4, "applied" ] ], acks
    assert_match(/\Areconcile-\h{32}\z/, OutboxRecord.first.correlation_id)
  end

  test "retention prunes old published outbox and old inbox under the runtime role" do
    old = Time.now.utc - (400 * 86_400)
    apply(server_config)
    apply(server_config)
    OutboxRecord.order(:occurred_at).first.update_columns(published_at: old)
    InboxRecord.first.update_columns(processed_at: old)

    Adapters::Messaging::Retention.new(options: UnioPlatform::RetentionOptions.from_env(UnioPlatform::Env.new({}))).run_once
    assert_equal 1, OutboxRecord.count
    assert_equal 1, InboxRecord.count
  end

  test "outbox gauges report zero when nothing is waiting" do
    assert_equal [ 0, 0.0 ], UnioPlatform::OutboxSampler.new(model: OutboxRecord, prefix: "unio_runtime").run_once
  end

  test "the runtime database role cannot read control data" do
    assert_raises(ActiveRecord::StatementInvalid) { ApplicationRecord.connection.select_all("SELECT * FROM public.mcp_server") }
  end
end
