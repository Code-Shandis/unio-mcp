# frozen_string_literal: true

require_relative "boot"

require "rails"
require "active_record/railtie"
require "rails/test_unit/railtie"

Bundler.require(*Rails.groups)

require "unio_platform"

module Runtime
  # unio-runtime serves no business HTTP: only health and metrics (UnioPlatform::Supervisor).
  class Application < Rails::Application
    config.load_defaults 8.1
    config.api_only = true
    config.time_zone = "UTC"
    config.secret_key_base = ENV.fetch("SECRET_KEY_BASE") { SecureRandom.hex(64) }

    config.active_record.dump_schema_after_migration = false
    config.active_record.migration_error = false
    config.active_record.maintain_test_schema = false

    config.logger = ActiveSupport::Logger.new($stdout).tap { |l| l.formatter = Logger::Formatter.new }
    config.log_level = ENV.fetch("LOG_LEVEL", "info").to_sym
  end
end
