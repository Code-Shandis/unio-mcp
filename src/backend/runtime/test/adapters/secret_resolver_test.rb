# frozen_string_literal: true

require "test_helper"
require "tmpdir"

class SecretResolverTest < ActiveSupport::TestCase
  setup do
    @directory = Dir.mktmpdir
    @tenant = SecureRandom.uuid
    @tenant_directory = File.join(@directory, @tenant.delete("-"))
    Dir.mkdir(@tenant_directory)
  end

  teardown { FileUtils.remove_entry(@directory) }

  def resolver(env = {}) = Adapters::Gateway::SecretResolver.new(directory: @directory, env: env)

  test "an env reference resolves only the variable provisioned for that tenant" do
    env = { Adapters::Gateway::SecretResolver.env_var_for(@tenant, "TOKEN") => "secret" }
    assert_equal "secret", resolver(env).resolve(@tenant, "env:TOKEN").value
    refute resolver(env).resolve(SecureRandom.uuid, "env:TOKEN").ok?
  end

  test "a tenant cannot name an arbitrary runtime environment variable" do
    refute resolver("PATH" => "/usr/bin", "MESSAGE_SIGNING_KEY" => "k").resolve(@tenant, "env:PATH").ok?
    refute resolver("MESSAGE_SIGNING_KEY" => "k").resolve(@tenant, "env:MESSAGE_SIGNING_KEY").ok?
  end

  test "a file reference reads from the tenant directory and trims" do
    File.write(File.join(@tenant_directory, "api.key"), "  s3cret\n")
    assert_equal "s3cret", resolver.resolve(@tenant, "file:api.key").value
  end

  test "malformed or traversing references are refused" do
    File.write(File.join(@directory, "outside"), "x")
    [ "file:../outside", "file:..", "file:.hidden", "file:a/b", "vault:x", "env:", "plain-secret", "env:A-B" ].each do |reference|
      refute resolver.resolve(@tenant, reference).ok?, reference
    end
  end

  test "empty, oversized and missing secret files are refused" do
    File.write(File.join(@tenant_directory, "empty"), "")
    File.write(File.join(@tenant_directory, "big"), "x" * 9000)
    %w[file:empty file:big file:absent].each { |r| refute resolver.resolve(@tenant, r).ok?, r }
  end
end
