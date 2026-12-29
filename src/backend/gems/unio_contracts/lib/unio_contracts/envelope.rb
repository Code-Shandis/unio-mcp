# frozen_string_literal: true

module UnioContracts
  class Envelope < Message
    field :message_id, :uuid
    field :type, :string
    field :version, :integer
    field :tenant_id, :uuid
    field :correlation_id, :string
    field :trace_parent, :string, optional: true
    field :occurred_at, :time
    field :payload, :object

    # nil when the body is not a well-formed envelope.
    def self.parse(body)
      from_h(JSON.parse(body.dup.force_encoding(Encoding::UTF_8)))
    rescue JSON::ParserError, InvalidMessage, EncodingError
      nil
    end

    NIL_TENANT = "00000000-0000-0000-0000-000000000000"
  end

  module Message::Coercions
    module_function

    def object(v) = v.is_a?(Hash) ? v : raise(ArgumentError)
  end
end
