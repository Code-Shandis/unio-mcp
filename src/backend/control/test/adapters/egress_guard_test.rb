# frozen_string_literal: true

require "test_helper"

class EgressGuardTest < ActiveSupport::TestCase
  def check(url, **options)
    Adapters::Security::EgressGuard.new(**options).validate(Domain::McpServer::Endpoint.parse(url))
  end

  test "blocks private literals" do
    %w[http://127.0.0.1/ http://10.0.0.5/ http://169.254.169.254/latest http://[::1]/ http://192.168.1.10:8080/].each do |url|
      assert_equal "egress.blocked", check(url).error.code, url
    end
  end

  test "blocks userinfo and other schemes" do
    assert_equal "egress.userinfo", check("http://a:b@93.184.216.34/").error.code
    assert_equal "egress.scheme", check("ftp://93.184.216.34/").error.code
  end

  test "blocks a name when any resolved address is internal" do
    resolver = ->(_) { [ IPAddr.new("93.184.216.34"), IPAddr.new("10.0.0.1") ] }
    assert_equal "egress.blocked", check("https://mixed.example/", resolver: resolver).error.code
  end

  test "reports unresolvable hosts" do
    resolver = ->(_) { raise UnioPlatform::NetworkPolicy::Unresolvable }
    assert_equal "egress.unresolvable", check("https://nowhere.example/", resolver: resolver).error.code
  end

  test "allows public literals and honours allow lists" do
    assert check("https://93.184.216.34/").success?
    assert check("http://127.0.0.1/", allowed_hosts: %w[127.0.0.1]).success?
    assert check("http://10.0.0.1/", allow_private_networks: true).success?
    assert_equal "egress.port", check("https://93.184.216.34:444/", allowed_ports: %w[443]).error.code
  end
end
