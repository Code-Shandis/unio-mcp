# frozen_string_literal: true

Rails.application.configure do
  config.enable_reloading = false
  config.eager_load = true
  config.log_level = ENV.fetch("LOG_LEVEL", "fatal").to_sym
end
