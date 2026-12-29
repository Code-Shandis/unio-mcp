# frozen_string_literal: true

class RuntimeWorkerRecord < ApplicationRecord
  self.table_name = "runtime_worker"
  self.primary_key = "instance_id"
end
