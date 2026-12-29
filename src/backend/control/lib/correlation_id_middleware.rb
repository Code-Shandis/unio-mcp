# frozen_string_literal: true

# Accepts only sane caller-supplied correlation ids (prevents log injection and header bloat) and echoes the id back.
class CorrelationIdMiddleware
  SAFE_ID = /\A[A-Za-z0-9_-]{1,64}\z/

  def initialize(app)
    @app = app
  end

  def call(env)
    incoming = env["HTTP_X_CORRELATION_ID"]
    id = incoming&.match?(SAFE_ID) ? incoming : SecureRandom.hex(16)
    env["HTTP_X_REQUEST_ID"] = id # becomes Rails' request_id, which tags every log line
    env["unio.correlation_id"] = id
    Current.correlation_id = id
    status, headers, body = @app.call(env)
    headers["x-correlation-id"] = id
    [ status, headers, body ]
  end
end
