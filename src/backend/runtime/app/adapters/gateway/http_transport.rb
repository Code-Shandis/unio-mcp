# frozen_string_literal: true

require "net/http"

module Adapters
  module Gateway
    # MCP Streamable HTTP. The socket is pinned to the address the guard validated, no proxy is used and
    # redirects are not followed, so a 30x can neither reach an unvalidated host nor carry the Authorization
    # header to one.
    class HttpTransport
      MAX_BYTES = 4 * 1024 * 1024

      attr_writer :protocol_version

      def initialize(uri:, address:, timeout:, bearer: nil)
        @uri = uri
        @address = address.to_s
        @timeout = timeout
        @bearer = bearer
      end

      def request(message) = post(message, message.fetch(:id))

      def notify(message)
        post(message, nil)
      end

      def close
        return unless @session_id

        connect { |http| http.request(build(Net::HTTP::Delete)) }
      rescue StandardError
        nil # ending the session is a courtesy
      end

      private

      def post(message, expected_id)
        request = build(Net::HTTP::Post)
        request["Content-Type"] = "application/json"
        request.body = JSON.generate(message)

        catch(:reply) do
          connect do |http|
            http.request(request) do |response|
              verify(response)
              @session_id ||= response["mcp-session-id"]
              read(response, expected_id) if expected_id
            end
          end
          raise McpClient::Error, "The server closed the connection without answering." if expected_id

          nil
        end
      end

      def connect(&block)
        http = Net::HTTP.new(@uri.hostname, @uri.port, nil) # nil: never honour proxy environment variables
        http.ipaddr = @address
        http.use_ssl = @uri.scheme == "https"
        http.open_timeout = http.read_timeout = http.write_timeout = @timeout
        http.max_retries = 0
        http.start(&block)
      end

      def build(verb)
        request = verb.new(@uri.request_uri)
        request["Accept"] = "application/json, text/event-stream"
        request["Authorization"] = "Bearer #{@bearer}" if @bearer
        request["Mcp-Session-Id"] = @session_id if @session_id
        request["MCP-Protocol-Version"] = @protocol_version if @protocol_version
        request
      end

      def verify(response)
        code = response.code.to_i
        raise McpClient::Unauthorized.new(code) if code == 401 || code == 403
        raise McpClient::Error, "Redirects are not followed (HTTP #{code})." if (300..399).cover?(code)
        raise McpClient::Error, "Response status code does not indicate success: #{code}." unless (200..299).cover?(code)
      end

      # Throws :reply with the JSON-RPC response matching +id+, from a JSON body or an SSE stream.
      def read(response, id)
        stream = response["content-type"].to_s.include?("text/event-stream")
        buffer = +""
        total = 0
        response.read_body do |chunk|
          total += chunk.bytesize
          raise McpClient::Error, "The server response is too large." if total > MAX_BYTES

          buffer << chunk
          next unless stream

          while (boundary = buffer.match(/\r?\n\r?\n/))
            event = buffer.slice!(0, boundary.end(0))
            data = event.each_line.filter_map { |l| l.delete_prefix("data:").strip if l.start_with?("data:") }.join("\n")
            match(data, id) unless data.empty?
          end
        end
        match(buffer, id) unless stream
      end

      def match(text, id)
        message = JSON.parse(text.dup.force_encoding(Encoding::UTF_8).scrub)
        throw :reply, message if message.is_a?(Hash) && message["id"] == id && !message.key?("method")
      rescue JSON::ParserError
        raise McpClient::Error, "The server sent a response that is not valid JSON."
      end
    end
  end
end
