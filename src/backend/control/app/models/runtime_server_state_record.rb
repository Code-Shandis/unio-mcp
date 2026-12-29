# frozen_string_literal: true

class RuntimeServerStateRecord < ApplicationRecord
  self.table_name = "runtime_server_state"
  self.primary_key = "server_id"
end
