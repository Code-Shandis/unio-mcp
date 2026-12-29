# frozen_string_literal: true

require "timeout"

module Adapters
  module Gateway
    # Connects to an MCP server over Streamable HTTP or STDIO, negotiates the protocol and discovers tools,
    # resources and prompts. Credentials are resolved here, inside the runtime, and never leave it.
    class Prober
      # Not a StandardError, so no intermediate rescue can swallow the overall deadline.
      class Deadline < Exception; end # rubocop:disable Lint/InheritException

      def initialize(options, guard: EndpointGuard.new(options), secrets: SecretResolver.new(directory: options.secrets_directory))
        @options = options
        @guard = guard
        @secrets = secrets
      end

      # +config+ responds to tenant_id, transport, endpoint, command, arguments, connect_timeout_seconds,
      # credential_secret_ref. Never raises for a misbehaving server.
      def probe(config)
        started = monotonic
        secret = nil
        unless config.credential_secret_ref.to_s.strip.empty?
          resolved = @secrets.resolve(config.tenant_id, config.credential_secret_ref)
          return result("credential_error", started, resolved.error) unless resolved.ok?

          secret = resolved.value
        end
        config.transport == "Stdio" ? probe_stdio(config, secret, started) : probe_http(config, secret, started)
      end

      private

      def probe_http(config, secret, started)
        verdict = @guard.check(config.endpoint)
        return result("blocked", started, verdict.reason) unless verdict.allowed
        # A bearer token over plain http would be readable on the wire. Only allowed in local-development mode.
        if secret && verdict.uri.scheme != "https" && !@options.allow_private_networks
          return result("blocked", started, "Credentials are only sent over https.")
        end

        seconds = timeout_of(config)
        with_client(started, secret, seconds, "Connection timed out.") do
          HttpTransport.new(uri: verdict.uri, address: verdict.pinned_address, timeout: seconds, bearer: secret)
        end
      end

      def probe_stdio(config, secret, started)
        return result("blocked", started, "STDIO servers are disabled on this runtime.") unless @options.stdio_enabled
        if config.command.to_s.strip.empty? || !@options.stdio_allowed_commands.include?(config.command)
          return result("blocked", started, "This command is not on the runtime's STDIO allowlist.")
        end

        with_client(started, secret, timeout_of(config), "Process did not respond in time.") do
          StdioTransport.new(
            command: config.command, arguments: config.arguments.to_a, directory: @options.working_directory,
            environment: StdioTransport.child_environment(@options.stdio_inherit_environment, secret))
        end
      end

      def with_client(started, secret, seconds, timeout_message)
        transport = nil
        Timeout.timeout(seconds, Deadline) do
          transport = yield
          discover(McpClient.new(transport).connect, started)
        end
      rescue Deadline, Timeout::Error
        result("timeout", started, timeout_message)
      rescue McpClient::Unauthorized => e
        # A server that rejects the credential is a different problem from one that is down.
        result("unauthorized", started, e.message)
      rescue StandardError => e
        result("unreachable", started, redact(e.message, secret))
      ensure
        transport&.close # also ends a child process
      end

      def discover(client, started)
        tools = client.list("tools/list", "tools")
        # Optional capabilities: only ask for what the server declared, and never fail the probe over them.
        resources = client.capabilities["resources"] ? try_list { client.list("resources/list", "resources") } : []
        prompts = client.capabilities["prompts"] ? try_list { client.list("prompts/list", "prompts") } : []

        discovery = Domain::Discovery.new(
          protocol_version: clip(client.protocol_version, 40),
          server_name: clip(client.server_info["name"], 200), server_version: clip(client.server_info["version"], 100),
          tools: items(tools) { |t| [ t["name"], t["description"] ] },
          resources: items(resources) { |r| [ r["uri"], r["description"] || r["name"] ] },
          prompts: items(prompts) { |p| [ p["name"], p["description"] ] })

        Domain::ProbeResult.new(status: "healthy", tool_count: tools.size, latency_ms: elapsed(started), discovery: discovery)
      end

      def try_list
        yield
      rescue StandardError
        []
      end

      def items(list)
        list.first(UnioContracts::McpServerCatalogV1::MAX_ITEMS).filter_map do |entry|
          name, description = yield(entry)
          UnioContracts::CatalogItem.new(name: clip(name, 200), description: clip(description, 300)) if name.is_a?(String)
        end
      end

      # Server-supplied text: force it to be storable UTF-8 and bounded.
      def clip(text, max)
        text.is_a?(String) ? text.dup.force_encoding(Encoding::UTF_8).scrub.delete("\u0000")[0, max] : nil
      end

      def redact(message, secret)
        text = message.to_s.dup.force_encoding(Encoding::UTF_8).scrub
        text = text.gsub(secret, "***") if secret && !secret.empty? # never echo a credential into health data
        clip(text, 300)
      end

      def timeout_of(config) = config.connect_timeout_seconds.to_i.clamp(1, 60)

      def result(status, started, error) = Domain::ProbeResult.new(status: status, error: error, latency_ms: elapsed(started))

      def monotonic = Process.clock_gettime(Process::CLOCK_MONOTONIC)
      def elapsed(started) = ((monotonic - started) * 1000).round
    end
  end
end
