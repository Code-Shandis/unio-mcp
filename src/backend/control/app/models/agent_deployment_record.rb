# frozen_string_literal: true

class AgentDeploymentRecord < ApplicationRecord
  self.table_name = "agent_deployment"
  self.primary_key = "id"
end
