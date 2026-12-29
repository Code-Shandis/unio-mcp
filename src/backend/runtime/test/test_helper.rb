# frozen_string_literal: true

ENV["RAILS_ENV"] ||= "test"
ENV["DB_USER"] ||= "unio_runtime"

require_relative "../config/environment"
require "rails/test_help"

module ActiveSupport
  class TestCase
    self.use_transactional_tests = false

    def wipe_runtime_tables
      [ ServerConfigRecord, ServerHealthRecord, ServerCatalogRecord, InboxRecord, OutboxRecord ].each(&:delete_all)
    end
  end
end
