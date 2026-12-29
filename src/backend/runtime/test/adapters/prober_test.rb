# frozen_string_literal: true

require "test_helper"
require "support/fixtures"
require "support/mcp_http_server"
require "tmpdir"

class HttpProberTest < ActiveSupport::TestCase
  include Fixtures

  TOKEN = "tok-3f9a2c"

  setup do
    @servers = []
    @directory = Dir.mktmpdir
  end

  teardown do
    @servers.each(&:stop)
    FileUtils.remove_entry(@directory)
  end

  def server(**options) = McpHttpServer.new(**options).tap { |s| @servers << s }

  def prober(allow_private: true, token: TOKEN, tenant: nil)
    env = tenant ? { Adapters::Gateway::SecretResolver.env_var_for(tenant, "TOKEN") => token } : {}
    options = Adapters::Gateway::Options.new(allow_private_networks: allow_private)
    Adapters::Gateway::Prober.new(options, secrets: Adapters::Gateway::SecretResolver.new(directory: @directory, env: env))
  end

  test "discovers tools, resources, prompts and the negotiated protocol of a real server" do
    result = prober.probe(server_config(endpoint: server.url))

    assert_equal "healthy", result.status, result.error
    assert_equal 2, result.tool_count
    assert_equal %w[echo env], result.discovery.tools.map(&:name)
    assert_equal [ "file:///readme" ], result.discovery.resources.map(&:name)
    assert_equal [ "greet" ], result.discovery.prompts.map(&:name)
    assert_equal "unio-test", result.discovery.server_name
    assert_equal "1.2.3", result.discovery.server_version
    assert_match(/\A\d{4}-\d{2}-\d{2}\z/, result.discovery.protocol_version)
  end

  test "a loopback target is blocked by default and never contacted" do
    target = server
    result = prober(allow_private: false).probe(server_config(endpoint: target.url))
    assert_equal "blocked", result.status
    assert_nil result.discovery
    assert_empty target.requests
  end

  test "an unreachable server is reported, not raised" do
    result = prober.probe(server_config(endpoint: "http://127.0.0.1:9/mcp"))
    assert_equal "unreachable", result.status
    assert_nil result.discovery
  end

  test "a server that never answers times out" do
    silent = TCPServer.new("127.0.0.1", 0)
    result = prober.probe(server_config(endpoint: "http://127.0.0.1:#{silent.addr[1]}/", connect_timeout_seconds: 1))
    assert_equal "timeout", result.status
    assert_operator result.latency_ms, :<, 3000
  ensure
    silent&.close
  end

  test "redirects are not followed" do
    redirect = TCPServer.new("127.0.0.1", 0)
    thread = Thread.new do
      client = redirect.accept
      client.readpartial(4096)
      client.write("HTTP/1.1 302 Found\r\nLocation: http://169.254.169.254/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")
      client.close
    end
    result = prober.probe(server_config(endpoint: "http://127.0.0.1:#{redirect.addr[1]}/"))
    assert_equal "unreachable", result.status
    assert_match(/Redirects are not followed/, result.error)
  ensure
    thread&.join(2)
    redirect&.close
  end

  test "without a credential a protected server is unauthorized, not unreachable" do
    result = prober.probe(server_config(endpoint: server(token: TOKEN).url))
    assert_equal "unauthorized", result.status
  end

  test "the resolved credential is sent as a bearer token and discovery works" do
    target = server(token: TOKEN)
    config = server_config(endpoint: target.url, credential_secret_ref: "env:TOKEN")
    result = prober(tenant: config.tenant_id).probe(config)
    assert_equal "healthy", result.status, result.error
    assert_includes target.requests, "Bearer #{TOKEN}"
  end

  test "a wrong credential is unauthorized and never appears in the result" do
    config = server_config(endpoint: server(token: TOKEN).url, credential_secret_ref: "env:TOKEN")
    result = prober(tenant: config.tenant_id, token: "wrong-secret-value").probe(config)
    assert_equal "unauthorized", result.status
    refute_includes result.inspect, "wrong-secret-value"
  end

  test "an unresolvable reference is a credential error and no connection is attempted" do
    target = server
    result = prober.probe(server_config(endpoint: target.url, credential_secret_ref: "env:MISSING"))
    assert_equal "credential_error", result.status
    assert_empty target.requests
  end

  test "credentials are never sent over plain http to a public host" do
    config = server_config(endpoint: "http://93.184.216.34/mcp", credential_secret_ref: "env:TOKEN")
    result = prober(allow_private: false, tenant: config.tenant_id).probe(config)
    assert_equal "blocked", result.status
    assert_equal "Credentials are only sent over https.", result.error
  end
end
