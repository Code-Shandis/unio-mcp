# frozen_string_literal: true

class InboxRecord < ApplicationRecord
  self.table_name = "inbox_message"
  self.primary_key = "message_id"
end
