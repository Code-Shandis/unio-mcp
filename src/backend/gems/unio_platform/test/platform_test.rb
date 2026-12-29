# frozen_string_literal: true

require "minitest/autorun"
require "unio_platform"

class SignerTest < Minitest::Test
  def test_accepts_only_the_exact_body_and_key
    signature = UnioPlatform::Signer.sign("body", "key")
    assert UnioPlatform::Signer.verify("body", signature, "key")
    refute UnioPlatform::Signer.verify("bodY", signature, "key")
    refute UnioPlatform::Signer.verify("body", signature, "other")
    refute UnioPlatform::Signer.verify("body", nil, "key")
  end
end

class NetworkPolicyTest < Minitest::Test
  def test_blocks_non_public_addresses
    %w[127.0.0.1 10.1.2.3 172.16.0.1 192.168.1.1 169.254.169.254 100.64.0.1 0.0.0.0 224.0.0.1 255.255.255.255
       ::1 :: fe80::1 fc00::1 fd12::1 ff02::1 ::ffff:127.0.0.1 ::ffff:10.0.0.1].each do |ip|
      assert UnioPlatform::NetworkPolicy.non_public?(ip), ip
    end
  end

  def test_allows_public_addresses
    %w[8.8.8.8 93.184.216.34 172.32.0.1 2606:4700:4700::1111 ::ffff:8.8.8.8].each do |ip|
      refute UnioPlatform::NetworkPolicy.non_public?(ip), ip
    end
  end
end

class EnvTest < Minitest::Test
  def test_typed_access
    env = UnioPlatform::Env.new("N" => "5", "B" => "True", "L" => "a, b ,", "E" => "")
    assert_equal 5, env.integer("N", 1)
    assert env.boolean("B")
    assert_equal %w[a b], env.list("L")
    assert_equal "d", env.string("E", "d")
    assert_raises(ArgumentError) { env.required("E") }
  end
end

class HealthTest < Minitest::Test
  def test_only_critical_failures_are_unhealthy
    degraded = UnioPlatform::Health.new.add("a") { true }.add("b", critical: false) { raise "down" }
    assert_equal "Degraded", degraded.status
    assert_equal "Unhealthy", UnioPlatform::Health.new.add("a") { false }.status
  end
end
