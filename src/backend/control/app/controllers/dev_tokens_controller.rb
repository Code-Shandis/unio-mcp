# frozen_string_literal: true

# Development ONLY (routed only when UNIO_ENVIRONMENT=Development). To be replaced by OIDC.
class DevTokensController < ApplicationController
  include RequestBinding

  def create
    return head(:not_found) unless container.dev_tokens_enabled?

    body = json_body
    tenant = string_field(body, "tenantId")
    raise ProblemDetails::Malformed unless tenant&.match?(Api::V1::BaseController::UUID)

    token = container.tokens.issue(tenant_id: tenant, subject: string_field(body, "subject") || "dev-user")
    render json: { accessToken: token }
  end
end
