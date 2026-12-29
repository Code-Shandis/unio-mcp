# frozen_string_literal: true

module UseCases
  # Turns ActiveModel errors into the API's validation Error. Field names are PascalCase (the UI maps them back).
  module Validation
    module_function

    def failure(input)
      return nil if input.valid?

      details = input.errors.group_by_attribute.to_h do |attribute, errors|
        [ attribute.to_s.camelize, errors.map(&:message) ]
      end
      Domain::Result.failure(Domain::Error.new(
        code: "validation.failed", message: "One or more validation errors occurred.", type: :validation, details: details))
    end
  end
end
