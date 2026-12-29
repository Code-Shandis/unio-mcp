# frozen_string_literal: true

module Api
  module V1
    # Order matters: identify the caller, rate limit (per tenant, else per IP), then require a tenant.
    class BaseController < ApplicationController
      UUID = /\A\h{8}-\h{4}-\h{4}-\h{4}-\h{12}\z/
      RATE_STORE = ActiveSupport::Cache::MemoryStore.new

      before_action :authenticate
      before_action :enforce_rate_limit
      before_action :require_tenant

      private

      attr_reader :tenant_id

      def authenticate
        scheme, token = request.authorization.to_s.split(" ", 2)
        @claims = scheme&.casecmp?("Bearer") ? container.tokens.verify(token.to_s) : nil
        @tenant_id = Adapters::Auth::JwtTokens.tenant_of(@claims)
      end

      # Single-instance fixed window. Redis-coordinated limits for several instances come later.
      def enforce_rate_limit
        window = Time.now.to_i / 60
        key = "rate:#{@tenant_id || request.remote_ip}:#{window}"
        head :too_many_requests if RATE_STORE.increment(key, 1, expires_in: 60).to_i > container.rate_limit_per_minute
      end

      def require_tenant
        return if @tenant_id
        return head(:forbidden) if @claims

        response.set_header("WWW-Authenticate", "Bearer")
        head :unauthorized
      end

      def server_id
        id = params[:id].to_s
        id.match?(UUID) ? id.downcase : nil
      end
    end
  end
end
