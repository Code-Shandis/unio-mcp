# frozen_string_literal: true

require "json"
require "time"

# Wire contracts are versioned (type + version + routing key), additive-only within a version,
# and carry no references to either plane's domain model.
module UnioContracts
  # The message can never be processed; retrying cannot help. Consumers dead-letter it.
  class InvalidMessage < StandardError; end
end

require_relative "unio_contracts/topology"
require_relative "unio_contracts/message"
require_relative "unio_contracts/envelope"
require_relative "unio_contracts/messages"
