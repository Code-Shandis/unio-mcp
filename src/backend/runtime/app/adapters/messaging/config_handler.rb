# frozen_string_literal: true

module Adapters
  module Messaging
    class ConfigHandler
      Contract = UnioContracts::McpServerConfigV1

      def initialize(apply:)
        @apply = apply
      end

      def supports?(envelope) = envelope.type == Contract.type_name && envelope.version == Contract.version

      def call(envelope) = @apply.call(envelope: envelope, config: Contract.from_h(envelope.payload))
    end
  end
end
