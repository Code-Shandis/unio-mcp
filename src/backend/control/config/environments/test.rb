# frozen_string_literal: true

Rails.application.configure do
  config.enable_reloading = false
  config.eager_load = true
  config.consider_all_requests_local = false
  config.action_dispatch.show_exceptions = :rescuable
  config.log_level = ENV.fetch("LOG_LEVEL", "fatal").to_sym
end
