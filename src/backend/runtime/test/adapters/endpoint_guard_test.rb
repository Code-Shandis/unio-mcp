# frozen_string_literal: true

require "test_helper"

class EndpointGuardTest < ActiveSupport::TestCase
  def check(url, addresses: nil, allow_private: false)
    options = Adapters::Gateway::Options.new(allow_private_networks: allow_private)
    resolver = ->(_) { addresses.map { |a| IPAddr.new(a) } }
    Adapters::Gateway::EndpointGuard.new(options, **(addresses ? { resolver: resolver } : {})).check(url)
  end

  test "internal literals are blocked" do
    %w[http://127.0.0.1/ http://10.0.0.1/ http://169.254.169.254/ http://[::1]/ http://[::ffff:127.0.0.1]/].each do |url|
      refute check(url).allowed, url
    end
  end

  test "bad schemes and forms are blocked" do
    [ "ftp://93.184.216.34/", "file:///etc/passwd", "/relative", "http://u:p@93.184.216.34/", "http://[bad", nil ].each do |url|
      refute check(url).allowed, url.inspect
    end
  end

  test "a name resolving to an internal address is blocked, also in a mixed answer" do
    refute check("https://a.example/", addresses: %w[10.0.0.1]).allowed
    refute check("https://a.example/", addresses: %w[93.184.216.34 127.0.0.1]).allowed
  end

  test "a public address is allowed and pinned" do
    verdict = check("https://a.example/", addresses: %w[93.184.216.34])
    assert verdict.allowed
    assert_equal "93.184.216.34", verdict.pinned_address.to_s
  end

  test "private networks can be enabled for development" do
    assert check("http://127.0.0.1:9/", allow_private: true).allowed
  end
end
