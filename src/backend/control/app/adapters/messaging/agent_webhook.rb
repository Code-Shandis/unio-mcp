# frozen_string_literal: true

require "net/http"
require "json"
require "securerandom"

module Adapters
  module Messaging
    # Tells the Factory that a package's state changed. Best effort: the Factory can also read the state.
    class AgentWebhook
      def initialize(url:, secret:)
        @url = url.to_s
        @secret = secret.to_s
      end

      def notify(package_id, status)
        return if @url.empty? || @secret.length < 32

        body = JSON.generate(deliveryId: SecureRandom.uuid, packageId: package_id, status: status)
        timestamp = Time.now.to_i
        uri = URI(@url)
        Net::HTTP.start(uri.host, uri.port, use_ssl: uri.scheme == "https", open_timeout: 3, read_timeout: 5) do |http|
          http.post(uri.request_uri, body, "Content-Type" => "application/json", "X-Unio-Timestamp" => timestamp.to_s,
            "X-Unio-Signature" => Security::RequestSignature.sign(@secret, timestamp, body))
        end
      rescue IOError, SystemCallError, SocketError, Timeout::Error, OpenSSL::SSL::SSLError, URI::Error => e
        Rails.logger.warn("Agent webhook failed: #{e.class}")
      end
    end
  end
end
