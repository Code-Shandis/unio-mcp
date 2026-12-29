# frozen_string_literal: true

require "test_helper"

# Use cases against in-memory ports: no database, cache or network.
class McpServerUseCasesTest < ActiveSupport::TestCase
  class FakeRepository
    attr_reader :rows

    def initialize = @rows = {}
    def find(tenant, id) = rows[id]&.then { |s| s if s.tenant_id == tenant && !s.deleted? }
    def name_taken?(tenant, name, env) = rows.values.any? { |s| s.tenant_id == tenant && s.name == name && s.environment == env && !s.deleted? }
    def add(server) = rows[server.id] = server
    def save(server) = rows[server.id] = server
    def list(*, **) = [ rows.values, rows.size ]
  end

  class FakeCache
    attr_reader :store

    def initialize = @store = {}
    def fetch(key, _ttl) = store.fetch(key) { yield&.tap { |v| store[key] = v } }
    def delete(key) = store.delete(key)
  end

  class Guard
    def initialize(allow) = @allow = allow
    def validate(_) = @allow ? Domain::Result.success : Domain::Result.failure(Domain::Error.validation("egress.blocked", "blocked"))
  end

  setup do
    @repository = FakeRepository.new
    @cache = FakeCache.new
    @tenant = SecureRandom.uuid
    @clock = -> { Time.now.utc }
  end

  def command(**overrides)
    UseCases::McpServers::RegisterCommand.new(
      { name: "s", transport: "StreamableHttp", environment: "Development", endpoint: "https://example.com/mcp" }.merge(overrides))
  end

  def register(command = self.command, allow: true)
    UseCases::McpServers::Register.new(repository: @repository, endpoint_guard: Guard.new(allow), clock: @clock)
      .call(tenant_id: @tenant, command: command)
  end

  test "register persists and returns the representation without the credential reference" do
    result = register(command(credential_secret_ref: "env:TOKEN"))
    assert result.success?
    assert_equal 1, @repository.rows.size
    refute result.value.key?("credentialSecretRef")
  end

  test "register saves nothing when the egress guard denies" do
    assert_equal "egress.blocked", register(allow: false).error.code
    assert_empty @repository.rows
  end

  test "register rejects a duplicate name in the same environment" do
    register
    assert_equal "mcp_server.name_taken", register.error.code
  end

  test "validation failures carry field details" do
    error = register(command(name: "", transport: nil, endpoint: "nope", credential_secret_ref: "sk-raw-secret")).error
    assert_equal "validation.failed", error.code
    assert_equal %w[CredentialSecretRef Endpoint Name Transport], error.details.keys.sort
    refute_includes error.details.to_s, "sk-raw-secret"
  end

  test "get is cached and invalidated when the server is disabled" do
    id = register.value["id"]
    get = UseCases::McpServers::Get.new(repository: @repository, cache: @cache)
    assert_equal "Registered", get.call(tenant_id: @tenant, id: id).value["status"]
    assert_equal 1, @cache.store.size

    UseCases::McpServers::SetEnabled.new(repository: @repository, cache: @cache, clock: @clock)
      .call(tenant_id: @tenant, id: id, enabled: false)
    assert_empty @cache.store
    assert_equal "Disabled", get.call(tenant_id: @tenant, id: id).value["status"]
  end

  test "get of an unknown id is not found and not cached" do
    result = UseCases::McpServers::Get.new(repository: @repository, cache: @cache).call(tenant_id: @tenant, id: SecureRandom.uuid)
    assert_equal :not_found, result.error.type
    assert_empty @cache.store
  end

  test "list validates paging and sort" do
    query = UseCases::McpServers::ListQuery.new(page: 0, page_size: 101, sort: "size")
    error = UseCases::McpServers::List.new(repository: @repository).call(tenant_id: @tenant, query: query).error
    assert_equal %w[Page PageSize Sort], error.details.keys.sort
  end
end
