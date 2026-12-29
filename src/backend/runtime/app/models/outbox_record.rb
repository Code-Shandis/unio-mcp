# frozen_string_literal: true

class OutboxRecord < ApplicationRecord
  self.table_name = "outbox_message"
  self.primary_key = "id"
end
