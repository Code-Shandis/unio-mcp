# frozen_string_literal: true

require "test_helper"

class ReportingPolicyTest < ActiveSupport::TestCase
  Previous = Struct.new(:status, :tool_count, :error, :config_version, :reported_at, :checked_at, :content_hash)

  setup do
    @now = Time.now.utc
    @previous = Previous.new("healthy", 2, nil, 1, @now - 10, @now - 10, "h")
    @same = Domain::ProbeResult.new(status: "healthy", tool_count: 2, latency_ms: 1)
  end

  def policy = Domain::ReportingPolicy

  test "health is reported on change and as a heartbeat" do
    refute policy.report_health?(@previous, @same, 1, @now)
    assert policy.report_health?(nil, @same, 1, @now)
    assert policy.report_health?(@previous, @same, 2, @now)
    assert policy.report_health?(@previous, @same.with(status: "timeout"), 1, @now)
    assert policy.report_health?(@previous, @same, 1, @now + 301)
  end

  test "the catalog is reported on change and hourly" do
    refute policy.report_catalog?(@previous, "h", 1, @now)
    assert policy.report_catalog?(@previous, "other", 1, @now)
    assert policy.report_catalog?(@previous, "h", 1, @now + 3600)
  end

  test "stdio servers are probed less often unless their configuration changed" do
    refute policy.probe_due?("Stdio", @previous, 1, @now, 300)
    assert policy.probe_due?("Stdio", @previous, 2, @now, 300)
    assert policy.probe_due?("Stdio", @previous, 1, @now + 300, 300)
    assert policy.probe_due?("StreamableHttp", @previous, 1, @now, 300)
  end
end
