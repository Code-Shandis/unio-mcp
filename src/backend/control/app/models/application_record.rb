# frozen_string_literal: true

# ActiveRecord classes are persistence mappings only; behaviour lives in app/domain and app/use_cases.
class ApplicationRecord < ActiveRecord::Base
  primary_abstract_class

  # "type" is an ordinary column here (message type), not single-table inheritance.
  self.inheritance_column = nil
end
