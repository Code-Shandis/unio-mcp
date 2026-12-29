# frozen_string_literal: true

# Persistence mappings only. The runtime sees ONLY its own schema.
class ApplicationRecord < ActiveRecord::Base
  primary_abstract_class

  self.inheritance_column = nil
end
