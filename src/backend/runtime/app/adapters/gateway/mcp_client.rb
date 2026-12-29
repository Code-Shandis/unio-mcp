# frozen_string_literal: true

module Adapters
  module Gateway
    # The slice of the Model Context Protocol a health probe needs: initialize, then list tools, resources and
    # prompts. Transport-independent; transports respond to request(message), notify(message) and close.
    class McpClient
      class Error < StandardError; end

      class Unauthorized < Error
        attr_reader :status

        def initialize(status)
          @status = status
          super("The server rejected the credentials (HTTP #{status}).")
        end
      end

      PROTOCOL_VERSION = "2025-11-25"
      MAX_PAGES = 100

      attr_reader :protocol_version, :server_info, :capabilities

      def initialize(transport)
        @transport = transport
        @next_id = 0
      end

      def connect
        result = call("initialize",
          protocolVersion: PROTOCOL_VERSION, capabilities: {}, clientInfo: { name: "unio-runtime", version: "0.1.0" })
        @protocol_version = result["protocolVersion"]
        @server_info = result["serverInfo"].is_a?(Hash) ? result["serverInfo"] : {}
        @capabilities = result["capabilities"].is_a?(Hash) ? result["capabilities"] : {}
        @transport.protocol_version = @protocol_version
        @transport.notify({ jsonrpc: "2.0", method: "notifications/initialized" })
        self
      end

      # All pages of a list method, e.g. list("tools/list", "tools").
      def list(method, key)
        items = []
        cursor = nil
        MAX_PAGES.times do
          result = call(method, **(cursor ? { cursor: cursor } : {}))
          items.concat(Array(result[key]).grep(Hash))
          cursor = result["nextCursor"]
          break unless cursor.is_a?(String) && !cursor.empty?
        end
        items
      end

      private

      def call(method, **params)
        id = (@next_id += 1)
        response = @transport.request({ jsonrpc: "2.0", id: id, method: method, params: params })
        raise Error, "Server error: #{response.dig('error', 'message')}" if response["error"].is_a?(Hash)
        raise Error, "The server sent an invalid response to #{method}." unless response["result"].is_a?(Hash)

        response["result"]
      end
    end
  end
end
