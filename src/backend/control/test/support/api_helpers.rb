# frozen_string_literal: true

module ApiHelpers
  # A public literal address: passes the egress guard without DNS or network access.
  PUBLIC_ENDPOINT = "http://93.184.216.34/mcp"

  def tenant = @tenant ||= SecureRandom.uuid

  def token(tenant: self.tenant, key: ENV.fetch("JWT_SIGNING_KEY"), lifetime: 3600)
    claims = { sub: "test", iss: "unio", aud: "unio-api", exp: Time.now.to_i + lifetime }
    claims[:tid] = tenant if tenant
    JWT.encode(claims, key, "HS256")
  end

  def bearer(value = token) = { "Authorization" => "Bearer #{value}" }

  def post_json(path, body, headers = {})
    post path, params: JSON.generate(body), headers: headers.merge("CONTENT_TYPE" => "application/json")
  end

  def register(headers: bearer, **fields)
    post_json "/api/v1/mcp-servers",
      { name: "srv-#{SecureRandom.hex(6)}", transport: "StreamableHttp", environment: "Development", endpoint: PUBLIC_ENDPOINT }.merge(fields),
      headers
    response.parsed_body
  end

  def with_container(overrides)
    previous = Rails.configuration.x.container
    Rails.configuration.x.container = Adapters::Container.new(UnioPlatform::Env.new(ENV.to_h.merge(overrides)))
    yield
  ensure
    Rails.configuration.x.container = previous
  end
end
