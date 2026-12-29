# frozen_string_literal: true

ENV["RAILS_ENV"] ||= "test"
ENV["UNIO_ENVIRONMENT"] = "Testing"
ENV["EGRESS_ALLOW_PRIVATE_NETWORKS"] = "false"

require_relative "../config/environment"
require "rails/test_help"

module ActiveSupport
  class TestCase
    # Real commits: RLS, transactions and optimistic concurrency are part of what is under test.
    # Isolation comes from a fresh tenant id per test.
    self.use_transactional_tests = false
  end
end
