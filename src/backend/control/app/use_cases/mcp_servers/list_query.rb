# frozen_string_literal: true

module UseCases
  module McpServers
    class ListQuery
      include ActiveModel::Model
      include ActiveModel::Attributes

      SORT_FIELDS = %w[name -name created -created status -status].freeze

      attribute :search
      attribute :environment
      attribute :status
      attribute :sort
      attribute :page, default: 1
      attribute :page_size, default: 25

      validate :validate_fields

      private

      def validate_fields
        errors.add(:page, message: "'Page' must be greater than or equal to '1'.") if page < 1
        errors.add(:page_size, message: "'Page Size' must be between 1 and 100. You entered #{page_size}.") unless (1..100).cover?(page_size)
        if search.to_s.length > 100
          errors.add(:search, message: "The length of 'Search' must be 100 characters or fewer. You entered #{search.length} characters.")
        end
        errors.add(:sort, message: "Sort must be one of: #{SORT_FIELDS.join(', ')}.") unless sort.nil? || SORT_FIELDS.include?(sort)
      end
    end
  end
end
