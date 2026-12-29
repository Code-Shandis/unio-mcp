# frozen_string_literal: true

module Api
  module V1
    class AgentPackagesController < BaseController
      include RequestBinding

      # Base64 of the largest accepted archive, plus the manifest.
      MAX_BODY = 16 * 1024 * 1024

      def create
        return head(:unsupported_media_type) unless request.media_type.to_s.match?(%r{\Aapplication/(.+\+)?json\z})
        return head(:content_too_large) if request.content_length.to_i > MAX_BODY
        return unless signed?

        body = json_body
        content = decode(body["package"])
        result = container.submit_agent_package.call(tenant_id:, subject:, content: content, sha256: string_field(body, "sha256"),
          manifest: body["manifest"], idempotency_key: request.headers["Idempotency-Key"])
        render_result result, success: lambda { |(dto, created)|
          response.set_header("Location", "/api/v1/agent-packages/#{dto['id']}")
          render json: dto, status: created ? :created : :ok
        }
      end

      def show
        return head(:not_found) unless server_id

        render_result container.get_agent_package.call(tenant_id:, id: server_id)
      end

      def deploy
        return head(:not_found) unless server_id
        return unless signed?

        result = container.deploy_agent_package.call(tenant_id:, subject:, package_id: server_id,
          environment: string_field(json_body, "environment"))
        render_result result, success: ->(dto) { render json: dto, status: :accepted }
      end

      def approve
        deployment_id = params[:deployment_id].to_s.downcase
        return head(:not_found) unless server_id && deployment_id.match?(UUID)

        render_result container.approve_agent_deployment.call(tenant_id:, subject:, package_id: server_id, deployment_id:)
      end

      private

      def subject = @claims["sub"].to_s[0, 200]

      def decode(value)
        raise ProblemDetails::Malformed unless value.is_a?(String)

        value.unpack1("m0")
      rescue ArgumentError
        raise ProblemDetails::Malformed
      end

      # Signatures are enforced once a signing key is configured, and required in Production.
      def signed?
        key = container.agent_signing_key
        return true if key.to_s.empty? && container.development?
        return true if Adapters::Security::RequestSignature.valid?(key, body: request.raw_post,
          timestamp: request.headers["X-Unio-Timestamp"], signature: request.headers["X-Unio-Signature"])

        render_problem(status: 401, code: "request.signature", title: "The request signature is missing or invalid.")
        false
      end
    end
  end
end
