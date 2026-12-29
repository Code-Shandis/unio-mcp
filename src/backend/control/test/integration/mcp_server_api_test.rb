# frozen_string_literal: true

require "test_helper"
require "support/api_helpers"

class McpServerApiTest < ActionDispatch::IntegrationTest
  include ApiHelpers

  test "unauthenticated requests are rejected" do
    get "/api/v1/mcp-servers"
    assert_response :unauthorized
    assert_equal "Bearer", response.headers["WWW-Authenticate"]

    get "/api/v1/mcp-servers", headers: { "Authorization" => "Bearer not-a-token" }
    assert_response :unauthorized
  end

  test "expired and wrongly signed tokens are rejected" do
    [ token(lifetime: -120), token(key: "another-key-0123456789-0123456789-abc") ].each do |bad|
      get "/api/v1/mcp-servers", headers: { "Authorization" => "Bearer #{bad}" }
      assert_response :unauthorized
    end
  end

  test "a token without a tenant claim is forbidden" do
    get "/api/v1/mcp-servers", headers: bearer(token(tenant: nil))
    assert_response :forbidden
  end

  test "register, get and list round-trip through postgres" do
    created = register(tags: %w[Search search], group: "core", credentialSecretRef: "env:TOKEN")
    assert_response :created
    assert_equal "/api/v1/mcp-servers/#{created['id']}", response.headers["Location"]
    assert_equal %w[search], created["tags"]
    refute created.key?("credentialSecretRef")

    get "/api/v1/mcp-servers/#{created['id']}", headers: bearer
    assert_equal created["name"], response.parsed_body["name"]

    get "/api/v1/mcp-servers?search=#{created['name'][0, 8]}&environment=development&status=Registered&sort=-status", headers: bearer
    assert_equal [ created["id"] ], response.parsed_body["items"].map { |i| i["id"] }
    assert_equal 1, response.parsed_body["totalPages"]
  end

  test "search treats wildcards literally" do
    register
    get "/api/v1/mcp-servers?search=%25", headers: bearer
    assert_equal 0, response.parsed_body["totalCount"]
  end

  test "tenants cannot see or modify each other's servers" do
    id = register["id"]
    other = bearer(token(tenant: SecureRandom.uuid))

    get "/api/v1/mcp-servers/#{id}", headers: other
    assert_response :not_found
    post "/api/v1/mcp-servers/#{id}/disable", headers: other
    assert_response :not_found
    delete "/api/v1/mcp-servers/#{id}", headers: other
    assert_response :not_found
    get "/api/v1/mcp-servers", headers: other
    assert_equal 0, response.parsed_body["totalCount"]
  end

  test "row level security blocks access even without the application filter" do
    id = register["id"]
    assert_nil McpServerRecord.find_by(id: id), "no tenant set: no rows"
    Adapters::Persistence::TenantSession.with(SecureRandom.uuid) { assert_nil McpServerRecord.find_by(id: id) }
    Adapters::Persistence::TenantSession.with(tenant) { assert McpServerRecord.find_by(id: id) }
    assert_raises(ActiveRecord::StatementInvalid) do
      Adapters::Persistence::TenantSession.with(SecureRandom.uuid) do
        McpServerRecord.insert!(McpServerRecord.new.attributes.compact.merge(
          "id" => SecureRandom.uuid, "tenant_id" => tenant, "name" => "x", "transport" => "Stdio", "hosting_mode" => "Supervised",
          "environment" => "Development", "status" => "Registered", "arguments" => [], "tags" => [],
          "connect_timeout_seconds" => 1, "max_retries" => 1, "created_at" => Time.now, "updated_at" => Time.now))
      end
    end
  end

  test "ssrf targets are refused" do
    %w[http://127.0.0.1/mcp http://169.254.169.254/latest http://10.0.0.1/ http://localhost/mcp].each do |url|
      register(endpoint: url)
      assert_response :bad_request, url
      assert_equal "egress.blocked", response.parsed_body["code"]
    end
  end

  test "validation errors are problem details with field errors and the correlation id" do
    post_json "/api/v1/mcp-servers", { name: "" }, bearer.merge("X-Correlation-ID" => "abc-123")
    assert_response :bad_request
    assert_equal "application/problem+json", response.media_type
    body = response.parsed_body
    assert_equal "validation.failed", body["code"]
    assert_equal "abc-123", body["correlationId"]
    assert_equal "abc-123", response.headers["X-Correlation-ID"]
    assert body["errors"].key?("Name")
  end

  test "an unsafe correlation id is replaced" do
    get "/api/v1/mcp-servers", headers: bearer.merge("X-Correlation-ID" => "bad id <script>")
    assert_match(/\A\h{32}\z/, response.headers["X-Correlation-ID"])
  end

  test "malformed input is a 400 without internal details" do
    [ "{not json", "[1]", '{"name":5}', '{"transport":"Carrier"}', '{"maxRetries":"3"}' ].each do |body|
      post "/api/v1/mcp-servers", params: body, headers: bearer.merge("CONTENT_TYPE" => "application/json")
      assert_response :bad_request, body
      assert_equal "request.malformed", response.parsed_body["code"], body
    end
    get "/api/v1/mcp-servers?page=abc", headers: bearer
    assert_response :bad_request
  end

  test "a non-json body is unsupported" do
    post "/api/v1/mcp-servers", params: "name=a", headers: bearer.merge("CONTENT_TYPE" => "text/plain")
    assert_response :unsupported_media_type
  end

  test "a duplicate name conflicts but can be reused after delete" do
    first = register
    register(name: first["name"])
    assert_response :conflict
    assert_equal "mcp_server.name_taken", response.parsed_body["code"]

    delete "/api/v1/mcp-servers/#{first['id']}", headers: bearer
    assert_response :no_content
    register(name: first["name"])
    assert_response :created
  end

  test "disable then enable updates the status and invalidates the cache" do
    id = register["id"]
    get "/api/v1/mcp-servers/#{id}", headers: bearer # warm the cache

    post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
    assert_equal "Disabled", response.parsed_body["status"]
    get "/api/v1/mcp-servers/#{id}", headers: bearer
    assert_equal "Disabled", response.parsed_body["status"]

    post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
    assert_response :conflict
    post "/api/v1/mcp-servers/#{id}/enable", headers: bearer
    assert_equal "Registered", response.parsed_body["status"]
  end

  test "every change writes a configuration snapshot to the outbox" do
    id = register["id"]
    post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
    delete "/api/v1/mcp-servers/#{id}", headers: bearer

    rows = OutboxMessageRecord.where(tenant_id: tenant).order(:occurred_at)
    assert_equal [ 1, 2, 3 ], rows.map { |r| r.payload["configVersion"] }
    assert_equal [ true, false, false ], rows.map { |r| r.payload["enabled"] }
    assert_equal true, rows.last.payload["removed"]
    assert_equal "mcp-server.config.v1", rows.first.routing_key
  end

  test "a concurrent modification is detected" do
    id = register["id"]
    repository = Rails.configuration.x.container.repository
    stale = repository.find(tenant, id)
    post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
    stale.soft_delete(Time.now.utc)
    assert_raises(Adapters::Persistence::McpServerRepository::StaleRecord) { repository.save(stale) }
  end

  test "non-guid ids are not found" do
    get "/api/v1/mcp-servers/abc", headers: bearer
    assert_response :not_found
  end

  test "health, metrics and openapi are exposed anonymously" do
    get "/health/live"
    assert_equal "Healthy", response.body
    get "/health/ready"
    assert_equal "Healthy", response.body
    get "/metrics"
    assert_includes response.body, "http_server_request_duration_seconds"
    get "/openapi/v1.json"
    assert JSON.parse(response.body)["paths"].key?("/api/v1/mcp-servers")
  end

  test "dev tokens are not issued outside development" do
    post_json "/dev/token", { tenantId: SecureRandom.uuid }
    assert_response :not_found
  end

  test "dev tokens work in development" do
    with_container("UNIO_ENVIRONMENT" => "Development") do
      post_json "/dev/token", { tenantId: tenant }
      assert_response :success
      get "/api/v1/mcp-servers", headers: bearer(response.parsed_body["accessToken"])
      assert_response :success
    end
  end

  test "requests are rate limited per tenant" do
    with_container("RATE_LIMIT_PER_MINUTE" => "2") do
      headers = bearer(token(tenant: SecureRandom.uuid))
      statuses = Array.new(3) do
        get "/api/v1/mcp-servers", headers: headers
        response.status
      end
      assert_equal 429, statuses.last
    end
  end

  test "reads and writes keep working when redis is down" do
    with_container("REDIS_URL" => "redis://127.0.0.1:1/0") do
      id = register["id"]
      assert_response :created
      get "/api/v1/mcp-servers/#{id}", headers: bearer
      assert_response :success
      post "/api/v1/mcp-servers/#{id}/disable", headers: bearer
      assert_response :success
      get "/health/ready"
      assert_equal "Degraded", response.body
      assert_response :success
    end
  end

  test "the signing key must be strong and non-development outside development" do
    tokens = ->(key) { Adapters::Auth::JwtTokens.new(signing_key: key, issuer: "i", audience: "a") }
    assert_raises(RuntimeError) { tokens.call("short").validate_configuration!(development: true) }
    assert_raises(RuntimeError) { tokens.call("dev-#{'x' * 40}").validate_configuration!(development: false) }
    tokens.call("dev-#{'x' * 40}").validate_configuration!(development: true)
  end
end

class ResponseShapeTest < ActionDispatch::IntegrationTest
  include ApiHelpers

  test "problems carry a trace id and empty error responses have no content type" do
    register(name: "")
    assert response.parsed_body["traceId"].present?

    get "/api/v1/mcp-servers"
    assert_response :unauthorized
    assert_nil response.headers["Content-Type"]
  end
end

class EnumBindingTest < ActionDispatch::IntegrationTest
  include ApiHelpers

  test "enum values are accepted by name in any case or by number" do
    created = register(transport: 1, environment: "PRODUCTION")
    assert_response :created
    assert_equal %w[StreamableHttp Production], created.values_at("transport", "environment")

    register(transport: 3)
    assert_response :bad_request
  end
end
