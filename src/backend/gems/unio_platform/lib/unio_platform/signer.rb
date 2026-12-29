# frozen_string_literal: true

module UnioPlatform
  # HMAC-SHA256 message signing: the body came from a holder of the shared key and was not altered in transit.
  module Signer
    HEADER = "x-unio-signature"

    module_function

    def sign(body, key) = OpenSSL::HMAC.hexdigest("SHA256", key, body).upcase

    def verify(body, signature, key)
      return false unless signature.is_a?(String) && !signature.empty?

      expected = sign(body, key)
      expected.bytesize == signature.bytesize && OpenSSL.fixed_length_secure_compare(expected, signature)
    end
  end
end
