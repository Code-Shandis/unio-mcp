# frozen_string_literal: true

class RuntimeServerHealthRecord < ApplicationRecord
  self.table_name = "runtime_server_health"
  self.primary_key = "server_id"
end
