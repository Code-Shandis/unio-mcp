# frozen_string_literal: true

require "test_helper"

class McpServerDomainTest < ActiveSupport::TestCase
  def register(**overrides)
    Domain::McpServer.register(**{
      tenant_id: SecureRandom.uuid, name: "  Search  ", description: nil, transport: "StreamableHttp",
      hosting_mode: "Remote", environment: "Development",
      endpoint: Domain::McpServer::Endpoint.parse("HTTPS://Example.com"), command: nil, arguments: nil, group: " ",
      tags: nil, connect_timeout_seconds: 15, max_retries: 3, credential_secret_ref: nil, now: Time.now.utc
    }.merge(overrides))
  end

  def stdio(**overrides) = register(transport: "Stdio", hosting_mode: "Supervised", endpoint: nil, command: "server", **overrides)

  def endpoint(url) = Domain::McpServer::Endpoint.parse(url)

  test "registers a remote http server with a normalised name and endpoint" do
    server = register.value
    assert_equal "Search", server.name
    assert_equal "https://example.com/", server.endpoint
    assert_equal "Registered", server.status
    assert_equal 1, server.config_version
    assert_nil server.group
    refute server.lifecycle_controllable?
  end

  test "rejects blank and over-long names" do
    assert_equal "mcp_server.name_invalid", register(name: "  ").error.code
    assert_equal "mcp_server.name_invalid", register(name: "x" * 121).error.code
  end

  test "http servers cannot be supervised and need an http endpoint without credentials" do
    assert_equal "mcp_server.hosting_invalid", register(hosting_mode: "Supervised").error.code
    assert_equal "mcp_server.endpoint_invalid", register(endpoint: endpoint("ftp://example.com")).error.code
    assert_equal "mcp_server.endpoint_invalid", register(endpoint: nil).error.code
    assert_equal "mcp_server.endpoint_credentials", register(endpoint: endpoint("https://u:p@example.com")).error.code
  end

  test "stdio requires a command and supervision" do
    assert_equal "mcp_server.command_required", stdio(command: " ").error.code
    assert_equal "mcp_server.hosting_invalid", stdio(hosting_mode: "Remote").error.code
    assert stdio.value.ensure_lifecycle_controllable.success?
    assert_equal "mcp_server.remote_not_controllable", register.value.ensure_lifecycle_controllable.error.code
  end

  test "tags are normalised and deduplicated" do
    assert_equal %w[a b], register(tags: [ " A", "a", "B", " " ]).value.tags
  end

  test "rejects out of range timeout and retries" do
    assert_equal "mcp_server.timeout_invalid", register(connect_timeout_seconds: 0).error.code
    assert_equal "mcp_server.retries_invalid", register(max_retries: 11).error.code
  end

  test "disable and enable follow state rules and bump the configuration version" do
    server = register.value
    now = Time.now.utc
    assert_equal "mcp_server.not_disabled", server.enable(now).error.code
    assert server.disable(now).success?
    assert_equal "mcp_server.already_disabled", server.disable(now).error.code
    assert server.enable(now).success?
    server.soft_delete(now)
    assert_equal 4, server.config_version
  end
end
