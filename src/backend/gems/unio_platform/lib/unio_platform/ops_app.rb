# frozen_string_literal: true

module UnioPlatform
  # The HTTP surface of a background process: liveness, readiness and metrics. No business traffic.
  class OpsApp
    def initialize(health)
      @health = health
    end

    def call(env)
      case env["PATH_INFO"]
      when "/health/live" then Health.response("Healthy")
      when "/health/ready" then Health.response(@health.status)
      when "/metrics" then [ 200, { "content-type" => Metrics::CONTENT_TYPE }, [ Metrics.render ] ]
      else [ 404, { "content-type" => "text/plain" }, [ "Not found" ] ]
      end
    end
  end
end
