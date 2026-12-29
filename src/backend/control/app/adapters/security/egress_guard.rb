# frozen_string_literal: true

module Adapters
  module Security
    # Registration-time SSRF guard for user-supplied endpoints. The runtime re-resolves and pins the address again
    # at connection time (anti DNS-rebinding).
    class EgressGuard
      def initialize(allow_private_networks: false, allowed_hosts: [], allowed_ports: [], resolver: UnioPlatform::NetworkPolicy.method(:resolve))
        @allow_private_networks = allow_private_networks
        @allowed_hosts = allowed_hosts.map(&:downcase)
        @allowed_ports = allowed_ports.map(&:to_i)
        @resolver = resolver
      end

      def validate(endpoint)
        return deny("egress.scheme", "Only http and https endpoints are allowed.") unless endpoint.http?
        return deny("egress.userinfo", "Credentials in the URL are not allowed.") if endpoint.credentials?
        if @allowed_ports.any? && !@allowed_ports.include?(endpoint.port)
          return deny("egress.port", "Port #{endpoint.port} is not allowed.")
        end
        return Domain::Result.success if @allow_private_networks || @allowed_hosts.include?(endpoint.host.downcase)

        literal = UnioPlatform::NetworkPolicy.literal(endpoint.host)
        addresses = literal ? [ literal ] : @resolver.call(endpoint.host)
        if addresses.empty? || addresses.any? { |a| UnioPlatform::NetworkPolicy.non_public?(a) }
          return deny("egress.blocked", "Endpoint resolves to a non-public address and is blocked by egress policy.")
        end

        Domain::Result.success
      rescue UnioPlatform::NetworkPolicy::Unresolvable
        deny("egress.unresolvable", "Host could not be resolved.")
      end

      private

      def deny(code, message) = Domain::Result.failure(Domain::Error.validation(code, message))
    end
  end
end
