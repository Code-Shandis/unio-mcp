# frozen_string_literal: true

class ServerConfigRecord < ApplicationRecord
  self.table_name = "mcp_server_config"
  self.primary_key = "server_id"
end
