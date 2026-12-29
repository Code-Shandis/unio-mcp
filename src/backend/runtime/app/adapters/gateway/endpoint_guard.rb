# frozen_string_literal: true

module Adapters
  module Gateway
    # SSRF guard for outbound MCP connections. Resolves the host ONCE and returns the address to connect to,
    # so a later DNS answer cannot redirect the connection to an internal address (DNS rebinding).
    class EndpointGuard
      Verdict = Data.define(:allowed, :reason, :uri, :pinned_address)
      Policy = UnioPlatform::NetworkPolicy

      def initialize(options, resolver: Policy.method(:resolve))
        @options = options
        @resolver = resolver
      end

      def check(endpoint)
        uri = parse(endpoint)
        return deny("Endpoint is not an absolute URL.") unless uri
        return deny("Only http and https endpoints are allowed.") unless %w[http https].include?(uri.scheme) && !uri.host.to_s.empty?
        return deny("Credentials in the URL are not allowed.") if uri.userinfo

        literal = Policy.literal(uri.hostname)
        addresses = literal ? [ literal ] : @resolver.call(uri.hostname)
        return deny("Host could not be resolved.") if addresses.empty?

        # Every resolved address must be acceptable: a mixed answer is how rebinding tricks slip through.
        if !@options.allow_private_networks && addresses.any? { |a| Policy.non_public?(a) }
          return deny("Endpoint resolves to a private, loopback or link-local address.")
        end

        Verdict.new(allowed: true, reason: nil, uri: uri, pinned_address: addresses.first)
      rescue Policy::Unresolvable
        deny("Host could not be resolved.")
      end

      private

      def parse(endpoint)
        uri = URI.parse(endpoint.to_s)
        uri.absolute? ? uri : nil
      rescue URI::Error
        nil
      end

      def deny(reason) = Verdict.new(allowed: false, reason: reason, uri: nil, pinned_address: nil)
    end
  end
end
