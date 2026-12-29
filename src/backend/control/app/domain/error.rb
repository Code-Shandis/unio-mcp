# frozen_string_literal: true

module Domain
  # An expected, caller-visible failure. +type+ decides the HTTP status at the edge.
  Error = Data.define(:code, :message, :type, :details) do
    def initialize(code:, message:, type: :failure, details: nil)
      super
    end

    def self.validation(code, message) = new(code: code, message: message, type: :validation)
    def self.not_found(code, message) = new(code: code, message: message, type: :not_found)
    def self.conflict(code, message) = new(code: code, message: message, type: :conflict)
  end
end
