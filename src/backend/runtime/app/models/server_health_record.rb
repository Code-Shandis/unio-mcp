# frozen_string_literal: true

class ServerHealthRecord < ApplicationRecord
  self.table_name = "mcp_server_health"
  self.primary_key = "server_id"
end
