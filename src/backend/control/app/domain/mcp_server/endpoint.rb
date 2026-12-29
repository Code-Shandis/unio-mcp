# frozen_string_literal: true

module Domain
  class McpServer
    # A parsed, normalised absolute URL: lower-case scheme and host, no default port, at least "/" as path.
    class Endpoint
      attr_reader :uri

      # nil when the text is not an absolute URL.
      def self.parse(text)
        return nil unless text.is_a?(String)

        uri = URI.parse(text.strip)
        return nil unless uri.absolute? && uri.scheme

        new(uri.normalize)
      rescue URI::Error
        nil
      end

      def initialize(uri)
        @uri = uri
      end

      def http? = %w[http https].include?(uri.scheme) && !uri.host.to_s.empty?
      def credentials? = !uri.userinfo.nil?
      # Host without IPv6 brackets.
      def host = uri.hostname
      def port = uri.port
      def scheme = uri.scheme
      def to_s = uri.to_s
    end
  end
end
