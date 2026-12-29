# frozen_string_literal: true

class McpServerRecord < ApplicationRecord
  self.table_name = "mcp_server"
  self.primary_key = "id"
end
