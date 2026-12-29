# frozen_string_literal: true

require "minitest/autorun"
require "unio_contracts"
require "securerandom"

class ContractsTest < Minitest::Test
  def config(**overrides)
    {
      "serverId" => SecureRandom.uuid, "tenantId" => SecureRandom.uuid, "configVersion" => 1, "removed" => false,
      "enabled" => true, "name" => "a", "transport" => "StreamableHttp", "hostingMode" => "Remote",
      "environment" => "Development", "endpoint" => "https://example.com/", "command" => nil, "arguments" => [],
      "connectTimeoutSeconds" => 15, "maxRetries" => 3, "credentialSecretRef" => nil
    }.merge(overrides.transform_keys(&:to_s))
  end

  def test_round_trips_the_camel_case_wire_format
    wire = config
    assert_equal wire, UnioContracts::McpServerConfigV1.from_h(wire).to_h
  end

  def test_rejects_missing_and_mistyped_fields
    assert_raises(UnioContracts::InvalidMessage) { UnioContracts::McpServerConfigV1.from_h(config.except("serverId")) }
    assert_raises(UnioContracts::InvalidMessage) { UnioContracts::McpServerConfigV1.from_h(config(configVersion: "1")) }
    assert_raises(UnioContracts::InvalidMessage) { UnioContracts::McpServerConfigV1.from_h(config(tenantId: "nope")) }
    assert_raises(UnioContracts::InvalidMessage) { UnioContracts::McpServerConfigV1.from_h(nil) }
  end

  def test_envelope_parsing_returns_nil_for_malformed_input
    assert_nil UnioContracts::Envelope.parse("not json")
    assert_nil UnioContracts::Envelope.parse("[]")
    assert_nil UnioContracts::Envelope.parse('{"type":"x"}')
  end

  def test_routing_keys_carry_the_version
    assert_equal "mcp-server.config.v1", UnioContracts::McpServerConfigV1.routing_key
  end
end
