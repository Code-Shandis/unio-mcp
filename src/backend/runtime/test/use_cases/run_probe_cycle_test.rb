# frozen_string_literal: true

require "test_helper"
require "support/fixtures"

class RunProbeCycleTest < ActiveSupport::TestCase
  include Fixtures

  class FakeProber
    attr_accessor :result
    attr_reader :probed

    def initialize(result)
      @result = result
      @probed = Queue.new
    end

    def probe(target)
      probed << target.server_id
      result
    end
  end

  setup do
    wipe_runtime_tables
    @store = Adapters::Persistence::RuntimeStore.new
    discovery = Domain::Discovery.new(protocol_version: "p", server_name: "n", server_version: "v",
      tools: [ UnioContracts::CatalogItem.new(name: "echo", description: "d") ], resources: [], prompts: [])
    @prober = FakeProber.new(Domain::ProbeResult.new(status: "healthy", tool_count: 1, latency_ms: 3, discovery: discovery))
    @cycle = Adapters::Container.new.probe_cycle(prober: @prober)
  end

  def messages(type) = OutboxRecord.where(type: type).count

  test "records health per server, reports only changes and forgets disabled servers" do
    a = server_config
    b = server_config
    [ a, b ].each { |c| @store.save_config(c, received_at: Time.now.utc) }

    @cycle.call
    assert_equal 2, ServerHealthRecord.count
    assert_equal 2, messages("mcp-server.health")
    assert_equal 2, messages("mcp-server.catalog")

    @cycle.call # nothing changed
    assert_equal 2, messages("mcp-server.health")
    assert_equal 2, messages("mcp-server.catalog")

    @prober.result = Domain::ProbeResult.new(status: "unreachable", error: "down", latency_ms: 1)
    @cycle.call
    assert_equal 4, messages("mcp-server.health")
    assert_equal 2, ServerCatalogRecord.count, "the last known catalog is kept while unreachable"

    @store.save_config(server_config(server_id: a.server_id, tenant_id: a.tenant_id, config_version: 2, enabled: false),
      received_at: Time.now.utc)
    @cycle.call
    assert_equal [ b.server_id ], ServerHealthRecord.pluck(:server_id)
    assert_equal [ b.server_id ], ServerCatalogRecord.pluck(:server_id)
  end
end
