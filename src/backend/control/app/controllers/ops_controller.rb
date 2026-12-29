# frozen_string_literal: true

# Anonymous operational endpoints.
class OpsController < ApplicationController
  OPENAPI = Rails.root.join("config/openapi.json")

  def live = plain_health("Healthy")
  def ready = plain_health(container.api_health.status)

  def metrics
    render body: UnioPlatform::Metrics.render, content_type: UnioPlatform::Metrics::CONTENT_TYPE
  end

  def openapi = send_file(OPENAPI, type: "application/json", disposition: "inline")

  def not_found = head(:not_found)

  private

  def plain_health(status)
    response.set_header("Cache-Control", "no-store")
    render plain: status, status: status == "Unhealthy" ? 503 : 200
  end
end
