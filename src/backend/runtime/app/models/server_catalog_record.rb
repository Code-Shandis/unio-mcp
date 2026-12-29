# frozen_string_literal: true

class ServerCatalogRecord < ApplicationRecord
  self.table_name = "mcp_server_catalog"
  self.primary_key = "server_id"
end
