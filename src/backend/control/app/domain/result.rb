# frozen_string_literal: true

module Domain
  # Success with a value, or failure with an Error. Business failures are values, not exceptions.
  class Result
    attr_reader :error

    def self.success(value = nil) = new(value, nil)
    def self.failure(error) = new(nil, error)

    def initialize(value, error)
      @value = value
      @error = error
      freeze
    end

    def success? = error.nil?
    def failure? = !success?

    def value
      raise "Cannot read the value of a failed result (#{error.code})." if failure?

      @value
    end
  end
end
