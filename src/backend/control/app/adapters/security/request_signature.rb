# frozen_string_literal: true

require "openssl"

module Adapters
  module Security
    # "sha256=HMAC(key, '<unix time>.<raw body>')". Proves the sender holds the shared key and the body is recent.
    module RequestSignature
      TOLERANCE = 300

      module_function

      def sign(key, timestamp, body) = "sha256=#{OpenSSL::HMAC.hexdigest('SHA256', key, "#{timestamp}.#{body}")}"

      def valid?(key, timestamp:, signature:, body:, now: Time.now.to_i)
        return false if key.to_s.length < 32 || (now - timestamp.to_i).abs > TOLERANCE

        expected = sign(key, timestamp.to_i, body)
        signature.to_s.bytesize == expected.bytesize && OpenSSL.fixed_length_secure_compare(signature.to_s, expected)
      end
    end
  end
end
