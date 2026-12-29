# frozen_string_literal: true

require_relative "boot"

require "rails"
require "active_model/railtie"
require "active_record/railtie"
require "action_controller/railtie"
require "rails/test_unit/railtie"

Bundler.require(*Rails.groups)

require "unio_platform"
require_relative "../lib/bodyless_response_middleware"
require_relative "../lib/correlation_id_middleware"

module Control
  class Application < Rails::Application
    config.load_defaults 8.1
    config.api_only = true
    config.time_zone = "UTC"

    # Stateless API: bearer tokens only, no cookies or sessions, so no persistent secret is needed.
    config.secret_key_base = ENV.fetch("SECRET_KEY_BASE") { SecureRandom.hex(64) }
    config.hosts.clear

    # Migrations contain SQL that a schema dump would lose (Row-Level Security, grants), so never dump or load one.
    config.active_record.dump_schema_after_migration = false
    config.active_record.migration_error = false
    config.active_record.maintain_test_schema = false

    config.logger = ActiveSupport::TaggedLogging.new(
      ActiveSupport::Logger.new($stdout).tap { |l| l.formatter = Logger::Formatter.new })
    config.log_level = ENV.fetch("LOG_LEVEL", "info").to_sym
    config.log_tags = [ :request_id ]

    config.middleware.insert_before ActionDispatch::RequestId, CorrelationIdMiddleware
    config.middleware.insert_before ActionDispatch::RequestId, BodylessResponseMiddleware
    config.middleware.insert_before 0, UnioPlatform::Metrics::HttpMiddleware
  end
end
