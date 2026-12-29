# frozen_string_literal: true

require "active_record"
require "bunny"
require "concurrent"
require "ipaddr"
require "logger"
require "openssl"
require "socket"
require "unio_contracts"

# Mechanics both planes need. Nothing here knows about either plane's domain.
module UnioPlatform
  class << self
    attr_writer :logger

    def logger = @logger ||= Logger.new($stdout)
  end
end

%w[
  env signer messaging_config rabbit publisher service periodic_service reconnecting_service consumer
  outbox_relay outbox_sampler retention_options metrics health ops_app supervisor network_policy telemetry
].each { |f| require_relative "unio_platform/#{f}" }
