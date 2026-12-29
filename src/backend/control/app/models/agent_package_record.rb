# frozen_string_literal: true

class AgentPackageRecord < ApplicationRecord
  self.table_name = "agent_package"
  self.primary_key = "id"
end
