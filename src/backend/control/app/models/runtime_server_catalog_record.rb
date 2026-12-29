# frozen_string_literal: true

class RuntimeServerCatalogRecord < ApplicationRecord
  self.table_name = "runtime_server_catalog"
  self.primary_key = "server_id"
end
