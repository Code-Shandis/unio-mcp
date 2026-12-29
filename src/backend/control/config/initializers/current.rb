# frozen_string_literal: true

# Per-request context.
class Current < ActiveSupport::CurrentAttributes
  attribute :correlation_id
end
