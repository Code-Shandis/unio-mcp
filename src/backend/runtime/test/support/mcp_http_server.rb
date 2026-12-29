# frozen_string_literal: true

require "puma"
require "puma/server"
require_relative "test_mcp_server"

# Streamable HTTP on a random loopback port, optionally requiring a bearer token.
class McpHttpServer
  attr_reader :url, :requests

  def initialize(token: nil)
    transport = MCP::Server::Transports::StreamableHTTPTransport.new(TestMcpServer.build)
    @requests = requests = []
    app = lambda do |env|
      requests << env["HTTP_AUTHORIZATION"]
      next [ 401, {}, [] ] if token && env["HTTP_AUTHORIZATION"] != "Bearer #{token}"

      transport.call(env)
    end
    @server = Puma::Server.new(app, nil, log_writer: Puma::LogWriter.null)
    port = @server.add_tcp_listener("127.0.0.1", 0).addr[1]
    @server.run
    @url = "http://127.0.0.1:#{port}/mcp"
  end

  def stop = @server.stop(true)
end
