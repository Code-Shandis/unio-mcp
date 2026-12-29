# frozen_string_literal: true

require "redis"
require "jwt"

# The request body is parsed explicitly and strictly by the controllers (see RequestBinding).
ActionDispatch::Request.parameter_parsers = {}

Rails.application.configure do
  config.filter_parameters += %i[token password secret authorization credential]

  # Rebuilt on every code reload; adapters are memoised per container instance.
  config.to_prepare do
    Rails.configuration.x.container = Adapters::Container.new
  end

  config.after_initialize do
    UnioPlatform.logger = Rails.logger
  end
end
