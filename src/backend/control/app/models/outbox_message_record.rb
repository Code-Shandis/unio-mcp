# frozen_string_literal: true

class OutboxMessageRecord < ApplicationRecord
  self.table_name = "outbox_message"
  self.primary_key = "id"
end
