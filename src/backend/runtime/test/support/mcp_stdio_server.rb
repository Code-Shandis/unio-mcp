# frozen_string_literal: true

require_relative "test_mcp_server"

# STDIO carries the protocol on stdout: nothing else may write there.
MCP::Server::Transports::StdioTransport.new(TestMcpServer.build).open
