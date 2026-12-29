# frozen_string_literal: true

module UseCases
  module McpServers
    # Input of the Register use case, with its input validation. Enum values are canonical names or nil/unknown.
    class RegisterCommand
      include ActiveModel::Model
      include ActiveModel::Attributes

      CREDENTIAL_REFERENCE = /\A(env|file):[A-Za-z0-9._-]{1,100}\z/

      attribute :name
      attribute :description
      attribute :transport
      attribute :environment
      attribute :endpoint
      attribute :command
      attribute :arguments
      attribute :group
      attribute :tags
      attribute :connect_timeout_seconds, default: 15
      attribute :max_retries, default: 3
      attribute :credential_secret_ref

      validate :validate_fields

      private

      def validate_fields
        errors.add(:name, message: "'Name' must not be empty.") if name.to_s.strip.empty?
        max_length(:name, "Name", Domain::McpServer::MAX_NAME_LENGTH)
        max_length(:description, "Description", 2000)
        inclusion(:transport, "Transport", Domain::McpServer::TRANSPORTS)
        inclusion(:environment, "Environment", Domain::McpServer::ENVIRONMENTS)
        max_length(:endpoint, "Endpoint", 2048)
        errors.add(:endpoint, message: "Endpoint must be an absolute URL.") if endpoint && !Domain::McpServer::Endpoint.parse(endpoint)
        max_length(:command, "Command", 500)
        errors.add(:arguments, message: "At most 50 arguments.") if arguments && arguments.size > 50
        errors.add(:tags, message: "At most 20 tags.") if tags && tags.size > 20
        max_length(:group, "Group", 80)
        validate_credential_reference
      end

      # A reference to a secret the runtime holds, never the secret itself: this value is stored and published in clear text.
      def validate_credential_reference
        return if credential_secret_ref.to_s.empty?

        max_length(:credential_secret_ref, "Credential Secret Ref", 300)
        return if credential_secret_ref.match?(CREDENTIAL_REFERENCE)

        errors.add(:credential_secret_ref, message: "Credential must be a reference such as env:NAME or file:NAME, not the secret value.")
      end

      def max_length(attribute, label, limit)
        length = public_send(attribute).to_s.length
        return if length <= limit

        errors.add(attribute, message: "The length of '#{label}' must be #{limit} characters or fewer. You entered #{length} characters.")
      end

      def inclusion(attribute, label, allowed)
        return if allowed.include?(public_send(attribute))

        errors.add(attribute, message: "'#{label}' has a range of values which does not include '#{public_send(attribute)}'.")
      end
    end
  end
end
