# frozen_string_literal: true

require "resolv"

module UnioPlatform
  # What counts as a non-public address, shared by the registration-time and connection-time SSRF guards.
  module NetworkPolicy
    NON_PUBLIC_V4 = %w[
      0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12
      192.0.0.0/24 192.168.0.0/16 198.18.0.0/15 224.0.0.0/3
    ].map { |c| IPAddr.new(c) }.freeze

    # loopback, unspecified, link-local, site-local, unique-local, multicast
    NON_PUBLIC_V6 = %w[::/128 ::1/128 fe80::/10 fec0::/10 fc00::/7 ff00::/8].map { |c| IPAddr.new(c) }.freeze

    class Unresolvable < StandardError; end

    module_function

    def non_public?(address)
      ip = address.is_a?(IPAddr) ? address : IPAddr.new(address.to_s)
      ip = ip.native if ip.ipv4_mapped?
      (ip.ipv4? ? NON_PUBLIC_V4 : NON_PUBLIC_V6).any? { |range| range.include?(ip) }
    end

    # An address literal, or nil when +host+ is a name.
    def literal(host)
      bare = host.to_s.delete_prefix("[").delete_suffix("]")
      return nil if bare.include?("/")

      IPAddr.new(bare)
    rescue IPAddr::Error
      nil
    end

    # Every address the host resolves to, using the system resolver (the one the connection would use).
    def resolve(host)
      addresses = Addrinfo.getaddrinfo(host, nil, nil, :STREAM).map { |a| IPAddr.new(a.ip_address.split("%").first) }.uniq
      raise Unresolvable, "Host could not be resolved." if addresses.empty?

      addresses
    rescue SocketError
      raise Unresolvable, "Host could not be resolved."
    end
  end
end
