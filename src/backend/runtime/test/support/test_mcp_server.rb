# frozen_string_literal: true

# A real MCP server built with the OFFICIAL Ruby SDK, so the gateway's client is verified against an independent
# implementation. Tools: echo(message), env(name).
require "mcp"

module TestMcpServer
  def self.build
    echo = MCP::Tool.define(name: "echo", description: "Echo",
      input_schema: { properties: { message: { type: "string" } }, required: [ "message" ] }) do |message:, **|
      MCP::Tool::Response.new([ { type: "text", text: message } ])
    end
    env = MCP::Tool.define(name: "env", description: "Value of an environment variable of this process, or <unset>",
      input_schema: { properties: { name: { type: "string" } }, required: [ "name" ] }) do |name:, **|
      MCP::Tool::Response.new([ { type: "text", text: ENV.fetch(name, "<unset>") } ])
    end
    greet = MCP::Prompt.define(name: "greet", description: "Greets") { |_args, **| MCP::Prompt::Result.new(messages: []) }
    readme = MCP::Resource.new(uri: "file:///readme", name: "readme", description: "Read me")

    MCP::Server.new(name: "unio-test", version: "1.2.3", tools: [ echo, env ], prompts: [ greet ], resources: [ readme ])
  end
end
