# frozen_string_literal: true

# Rails labels empty responses (401, 404, 415...) text/html. There is no body, so there is no content type.
class BodylessResponseMiddleware
  def initialize(app)
    @app = app
  end

  def call(env)
    status, headers, body = @app.call(env)
    headers.delete("content-type") if status >= 400 && headers["content-type"].to_s.start_with?("text/html")
    [ status, headers, body ]
  end
end
