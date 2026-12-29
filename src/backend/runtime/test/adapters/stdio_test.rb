# frozen_string_literal: true

require "test_helper"
require "support/fixtures"

class StdioGatewayTest < ActiveSupport::TestCase
  include Fixtures

  SCRIPT = File.expand_path("../support/mcp_stdio_server.rb", __dir__)
  INHERIT = %w[PATH HOME LANG GEM_HOME].freeze

  def options(**overrides)
    Adapters::Gateway::Options.new(stdio_enabled: true, stdio_allowed_commands: [ RbConfig.ruby ],
      stdio_inherit_environment: INHERIT, **overrides)
  end

  def config(command: RbConfig.ruby, arguments: [ SCRIPT ], **overrides)
    server_config(transport: "Stdio", hosting_mode: "Supervised", endpoint: nil, command: command, arguments: arguments,
      connect_timeout_seconds: 30, **overrides)
  end

  def probe(config, options = self.options) = Adapters::Gateway::Prober.new(options).probe(config)

  test "stdio is blocked unless the runtime enables it" do
    result = probe(config, options(stdio_enabled: false))
    assert_equal [ "blocked", "STDIO servers are disabled on this runtime." ], [ result.status, result.error ]
  end

  test "only commands on the allowlist are ever started" do
    result = probe(config(command: "/bin/sh", arguments: [ "-c", "touch /tmp/unio-should-not-exist" ]))
    assert_equal "blocked", result.status
    refute File.exist?("/tmp/unio-should-not-exist")
  end

  test "an allowlisted server is started, probed and its tools discovered" do
    result = probe(config)
    assert_equal "healthy", result.status, result.error
    assert_equal %w[echo env], result.discovery.tools.map(&:name)
  end

  test "a command that cannot start is unreachable, not raised" do
    result = probe(config(command: "/no/such/binary"), options(stdio_allowed_commands: [ "/no/such/binary" ]))
    assert_equal "unreachable", result.status
  end

  test "the child environment holds only inherited variables and the credential" do
    current = { "PATH" => "/bin", "MESSAGE_SIGNING_KEY" => "k", "DB_PASSWORD" => "p" }
    environment = Adapters::Gateway::StdioTransport.child_environment(%w[PATH], "s", current)
    assert_equal({ "PATH" => "/bin", "UNIO_MCP_CREDENTIAL" => "s" }, environment)
  end

  test "a real child process sees the credential and none of the runtime's other environment" do
    ENV["UNIO_TEST_RUNTIME_ONLY"] = "do-not-leak"
    transport = Adapters::Gateway::StdioTransport.new(command: RbConfig.ruby, arguments: [ SCRIPT ], directory: Dir.tmpdir,
      environment: Adapters::Gateway::StdioTransport.child_environment(INHERIT, "s3cret"))
    client = Adapters::Gateway::McpClient.new(transport).connect
    value = ->(name) { client.send(:call, "tools/call", name: "env", arguments: { name: name }).dig("content", 0, "text") }

    assert_equal "s3cret", value.("UNIO_MCP_CREDENTIAL")
    assert_equal "<unset>", value.("UNIO_TEST_RUNTIME_ONLY")
    assert_equal "<unset>", value.("DB_PASSWORD")
  ensure
    ENV.delete("UNIO_TEST_RUNTIME_ONLY")
    transport&.close
  end

  test "a probed process does not outlive the probe, even when it hangs" do
    result = probe(config(command: "sleep", arguments: [ "987" ], connect_timeout_seconds: 1),
      options(stdio_allowed_commands: %w[sleep]))
    assert_equal "timeout", result.status
    assert_empty Dir["/proc/[0-9]*/cmdline"].select { |f| (File.read(f) rescue "").split("\0") == %w[sleep 987] }
  end
end
