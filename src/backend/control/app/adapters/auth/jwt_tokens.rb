# frozen_string_literal: true

module Adapters
  module Auth
    # HS256 bearer tokens. The tenant comes ONLY from the validated "tid" claim.
    class JwtTokens
      ALGORITHM = "HS256"
      CLOCK_SKEW = 30
      UUID = /\A\h{8}-\h{4}-\h{4}-\h{4}-\h{12}\z/

      def initialize(signing_key:, issuer:, audience:)
        @signing_key = signing_key.to_s
        @issuer = issuer
        @audience = audience
      end

      def validate_configuration!(development:)
        raise "JWT_SIGNING_KEY must be configured with at least 32 characters." if @signing_key.strip.length < 32
        return if development || !@signing_key.start_with?("dev-")

        raise "A development signing key must not be used outside Development."
      end

      def issue(tenant_id:, subject:, lifetime: 8 * 3600)
        now = Time.now.to_i
        JWT.encode({ sub: subject, tid: tenant_id, iss: @issuer, aud: @audience, nbf: now, exp: now + lifetime },
          @signing_key, ALGORITHM)
      end

      # The claims, or nil for anything not currently valid.
      def verify(token)
        return nil if @signing_key.empty?

        claims, = JWT.decode(token, @signing_key, true,
          algorithm: ALGORITHM, iss: @issuer, verify_iss: true, aud: @audience, verify_aud: true,
          required_claims: %w[exp iss aud], leeway: CLOCK_SKEW)
        claims
      rescue JWT::DecodeError
        nil
      end

      def self.tenant_of(claims)
        tid = claims && claims["tid"]
        tid.is_a?(String) && tid.match?(UUID) && tid != UnioContracts::Envelope::NIL_TENANT ? tid.downcase : nil
      end
    end
  end
end
