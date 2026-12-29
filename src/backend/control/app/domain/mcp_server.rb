# frozen_string_literal: true

module Domain
  # The MCP server registration aggregate. Pure Ruby: no persistence, HTTP or framework knowledge.
  #
  # Remote: an externally hosted endpoint the platform can observe but never start or stop.
  # Supervised: a process the platform launches itself (STDIO) and may start/stop/restart.
  class McpServer
    TRANSPORTS = %w[StreamableHttp Stdio].freeze
    HOSTING_MODES = %w[Remote Supervised].freeze
    ENVIRONMENTS = %w[Development Staging Production].freeze
    STATUSES = %w[Registered Connecting Ready Degraded Unreachable Disabled].freeze
    MAX_NAME_LENGTH = 120

    ATTRIBUTES = %i[
      id tenant_id name description transport hosting_mode environment status group endpoint command arguments tags
      connect_timeout_seconds max_retries config_version credential_secret_ref created_at updated_at deleted_at row_version
    ].freeze

    attr_reader(*ATTRIBUTES)

    class << self
      def register(tenant_id:, name:, description:, transport:, hosting_mode:, environment:, endpoint:, command:,
                   arguments:, group:, tags:, connect_timeout_seconds:, max_retries:, credential_secret_ref:, now:)
        name = name.to_s.strip
        if name.empty? || name.length > MAX_NAME_LENGTH
          return invalid("mcp_server.name_invalid", "Name is required and must be at most #{MAX_NAME_LENGTH} characters.")
        end
        unless (1..300).cover?(connect_timeout_seconds)
          return invalid("mcp_server.timeout_invalid", "Connect timeout must be between 1 and 300 seconds.")
        end
        return invalid("mcp_server.retries_invalid", "Max retries must be between 0 and 10.") unless (0..10).cover?(max_retries)

        transport_error = check_transport(transport, hosting_mode, endpoint, command)
        return Result.failure(transport_error) if transport_error

        Result.success(new(
          id: SecureRandom.uuid, tenant_id: tenant_id, name: name, description: description&.strip,
          transport: transport, hosting_mode: hosting_mode, environment: environment, status: "Registered",
          group: group.to_s.strip.empty? ? nil : group.strip,
          endpoint: transport == "StreamableHttp" ? endpoint.to_s : nil,
          command: transport == "Stdio" ? command.strip : nil,
          arguments: Array(arguments).dup.freeze,
          tags: Array(tags).map { |t| t.to_s.strip.downcase }.reject(&:empty?).uniq.freeze,
          connect_timeout_seconds: connect_timeout_seconds, max_retries: max_retries, config_version: 1,
          credential_secret_ref: credential_secret_ref, created_at: now, updated_at: now))
      end

      private

      def check_transport(transport, hosting_mode, endpoint, command)
        case transport
        when "StreamableHttp"
          if hosting_mode != "Remote"
            Error.validation("mcp_server.hosting_invalid", "HTTP servers are remote endpoints; the platform cannot supervise them.")
          elsif endpoint.nil? || !endpoint.http?
            Error.validation("mcp_server.endpoint_invalid", "An absolute http(s) endpoint is required.")
          elsif endpoint.credentials?
            Error.validation("mcp_server.endpoint_credentials", "Credentials must not be embedded in the endpoint URL; use a secret reference.")
          end
        when "Stdio"
          if hosting_mode != "Supervised"
            Error.validation("mcp_server.hosting_invalid", "STDIO servers must be supervised by the platform.")
          elsif command.to_s.strip.empty?
            Error.validation("mcp_server.command_required", "A command is required for STDIO servers.")
          end
        else
          Error.validation("mcp_server.transport_invalid", "Unknown transport.")
        end
      end

      def invalid(code, message) = Result.failure(Error.validation(code, message))
    end

    def initialize(**attributes)
      unknown = attributes.keys - ATTRIBUTES
      raise ArgumentError, "unknown attributes: #{unknown.join(', ')}" if unknown.any?

      ATTRIBUTES.each { |a| instance_variable_set(:"@#{a}", attributes[a]) }
    end

    def disabled? = status == "Disabled"
    def deleted? = !deleted_at.nil?
    def lifecycle_controllable? = hosting_mode == "Supervised"

    def disable(now)
      return conflict("mcp_server.already_disabled", "Server is already disabled.") if disabled?

      change_status("Disabled", now)
    end

    def enable(now)
      return conflict("mcp_server.not_disabled", "Server is not disabled.") unless disabled?

      change_status("Registered", now)
    end

    # Process lifecycle control is only meaningful for platform-supervised servers.
    def ensure_lifecycle_controllable
      return Result.success if lifecycle_controllable?

      conflict("mcp_server.remote_not_controllable",
        "This is a remote endpoint. UNIO can observe it but cannot start, stop or restart it.")
    end

    def soft_delete(now)
      return if deleted?

      @deleted_at = now
      touch(now)
    end

    private

    def change_status(status, now)
      @status = status
      touch(now)
      Result.success(self)
    end

    # config_version is bumped on every change runtime consumers must see (idempotent, order-tolerant publication).
    def touch(now)
      @config_version += 1
      @updated_at = now
    end

    def conflict(code, message) = Result.failure(Error.conflict(code, message))
  end
end
