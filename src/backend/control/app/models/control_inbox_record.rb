# frozen_string_literal: true

class ControlInboxRecord < ApplicationRecord
  self.table_name = "control_inbox_message"
  self.primary_key = "message_id"
end
