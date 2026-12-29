# frozen_string_literal: true

require "test_helper"
require "support/api_helpers"
require "zip"

class AgentPackagesApiTest < ActionDispatch::IntegrationTest
  include ApiHelpers

  KEY = "test-agent-signing-key-0123456789abcdef"

  def package(version: "1.0.0", instructions: "Help.", extra: {}, tamper: nil)
    files = { "agent.json" => "{}", "instructions/system.md" => instructions }.merge(extra)
    manifest = { "contract" => "unio.agent-package/v1", "entry" => "agent.json", "agent" => { "name" => "helper", "version" => version },
                 "files" => files.map { |p, b| { "path" => p, "sha256" => Digest::SHA256.hexdigest(b) } } }
    files[tamper] = "changed" if tamper
    buffer = Zip::OutputStream.write_buffer do |out|
      files.merge("manifest.json" => JSON.generate(manifest)).each do |path, body|
        out.put_next_entry(path)
        out.write(body)
      end
    end
    bytes = buffer.string
    { manifest: manifest.merge("owner" => "a@b.c"), package: [ bytes ].pack("m0"), sha256: Digest::SHA256.hexdigest(bytes) }
  end

  def signed(path, body, key: SecureRandom.uuid, headers: bearer, signing_key: KEY)
    raw = JSON.generate(body)
    time = Time.now.to_i
    with_container("AGENT_PACKAGE_SIGNING_KEY" => KEY) do
      post path, params: raw, headers: headers.merge("CONTENT_TYPE" => "application/json", "Idempotency-Key" => key,
        "X-Unio-Timestamp" => time.to_s, "X-Unio-Signature" => Adapters::Security::RequestSignature.sign(signing_key, time, raw))
    end
    response.parsed_body
  end

  def submit(body = package, **options) = signed("/api/v1/agent-packages", body, **options)

  test "registers once and is idempotent" do
    body = package
    first = submit(body, key: "release-0001")
    assert_response :created
    assert_equal "registered", first["status"]
    again = submit(body, key: "release-0001")
    assert_response :ok
    assert_equal first["id"], again["id"]
    get "/api/v1/agent-packages/#{first['id']}", headers: bearer
    assert_equal "helper", response.parsed_body["agent"]
  end

  test "a version cannot be replaced, and a key cannot be reused for other content" do
    submit(package, key: "release-0001")
    submit(package(instructions: "Different."))
    assert_response :conflict
    submit(package(version: "2.0.0"), key: "release-0001")
    assert_response :conflict
  end

  test "rejects unsigned, tampered and unsafe packages" do
    submit(signing_key: "another-key-that-is-long-enough-0123456789")
    assert_response :unauthorized
    submit(package(tamper: "instructions/system.md"))
    assert_response :bad_request
    submit(package(extra: { "../escape" => "x" }))
    assert_response :bad_request
    submit(package.merge(sha256: "0" * 64))
    assert_response :bad_request
    submit(package.merge(package: [ "not a zip" ].pack("m0"), sha256: Digest::SHA256.hexdigest("not a zip")))
    assert_response :bad_request
  end

  test "packages are invisible to other tenants" do
    id = submit["id"]
    get "/api/v1/agent-packages/#{id}", headers: bearer(token(tenant: SecureRandom.uuid))
    assert_response :not_found
    signed("/api/v1/agent-packages/#{id}/deployments", { environment: "Development" }, headers: bearer(token(tenant: SecureRandom.uuid)))
    assert_response :not_found
  end

  test "production waits for approval by a different person" do
    id = submit["id"]
    signed("/api/v1/agent-packages/#{id}/deployments", { environment: "Development" })
    assert_equal "approved", response.parsed_body["status"]
    pending = signed("/api/v1/agent-packages/#{id}/deployments", { environment: "Production" })
    assert_equal "pending_approval", pending["status"]
    path = "/api/v1/agent-packages/#{id}/deployments/#{pending['deploymentId']}/approve"
    post path, headers: bearer
    assert_response :conflict
    other = JWT.encode({ sub: "second", iss: "unio", aud: "unio-api", tid: tenant, exp: Time.now.to_i + 60 }, ENV.fetch("JWT_SIGNING_KEY"), "HS256")
    post path, headers: bearer(other)
    assert_equal "approved", response.parsed_body["status"]
    assert_equal "second", response.parsed_body["approvedBy"]
  end
end
