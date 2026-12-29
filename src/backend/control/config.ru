# frozen_string_literal: true

require_relative "config/environment"

# Fail fast on a missing or unsafe signing key: there is no default outside Development.
container = Rails.configuration.x.container
container.tokens.validate_configuration!(development: container.development?)

run Rails.application
Rails.application.load_server
