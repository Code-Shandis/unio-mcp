# frozen_string_literal: true

Rails.application.config.after_initialize do
  UnioPlatform.logger = Rails.logger
end
