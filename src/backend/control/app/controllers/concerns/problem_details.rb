# frozen_string_literal: true

# RFC 7807 responses. Nothing internal ever leaks to the client.
module ProblemDetails
  extend ActiveSupport::Concern

  STATUS = { validation: 400, not_found: 404, conflict: 409, forbidden: 403, unauthorized: 401, failure: 500 }.freeze

  class Malformed < StandardError; end

  def self.body(status:, code:, title:, correlation_id:, trace_id:, errors: nil)
    { type: "https://unio.dev/problems/#{code}", title: title, status: status, code: code, correlationId: correlation_id,
      errors: errors, traceId: trace_id }.compact
  end

  included do
    rescue_from StandardError do |e|
      status, code, title =
        case e
        when Adapters::Persistence::McpServerRepository::StaleRecord
          [ 409, "concurrency.conflict", "The resource was modified by someone else. Reload and retry." ]
        when ActiveRecord::RecordNotUnique
          [ 409, "conflict.duplicate", "A resource with the same unique values already exists." ]
        when ProblemDetails::Malformed, ActionController::BadRequest, ActionDispatch::Http::Parameters::ParseError
          [ 400, "request.malformed", "The request body could not be read." ]
        else
          [ 500, "internal.error", "An unexpected error occurred." ]
        end

      if status >= 500
        logger.error("Unhandled exception for #{request.path}: #{e.class}: #{e.message}\n#{e.backtrace&.first(15)&.join("\n")}")
      else
        logger.info("Handled #{code} for #{request.path}")
      end
      render_problem(status: status, code: code, title: title)
    end
  end

  private

  def render_problem(status:, code:, title:, errors: nil)
    render status: status, content_type: "application/problem+json",
      json: ProblemDetails.body(status:, code:, title:, errors:, correlation_id: Current.correlation_id,
        trace_id: UnioPlatform::Telemetry.trace_parent || request.request_id)
  end

  def render_result(result, success: ->(value) { render json: value })
    return success.call(result.value) if result.success?

    error = result.error
    render_problem(status: STATUS.fetch(error.type), code: error.code, title: error.message, errors: error.details)
  end
end
