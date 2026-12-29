# frozen_string_literal: true

require "tmpdir"

module Adapters
  module Gateway
    Options = Data.define(
      :allow_private_networks,  # loopback/private/link-local targets; off by default (SSRF protection)
      :probe_interval_seconds,
      :secrets_directory,       # one sub-directory per tenant: <dir>/<tenant id>/<name>
      :stdio_enabled,           # OFF by default: it executes programs on this host
      :stdio_allowed_commands,  # exact command names or absolute paths. Prefer wrappers: an interpreter runs arbitrary code
      :stdio_inherit_environment, # everything else (connection settings, signing keys...) is withheld from children
      :stdio_working_directory,
      :stdio_probe_interval_minutes
    ) do
      def initialize(allow_private_networks: false, probe_interval_seconds: 30, secrets_directory: "/run/secrets/unio",
                     stdio_enabled: false, stdio_allowed_commands: [],
                     stdio_inherit_environment: %w[PATH SystemRoot TEMP TMP HOME LANG], stdio_working_directory: nil,
                     stdio_probe_interval_minutes: 5)
        super
      end

      def self.from_env(env = UnioPlatform::Env.new)
        defaults = new
        new(
          allow_private_networks: env.boolean("GATEWAY_ALLOW_PRIVATE_NETWORKS"),
          probe_interval_seconds: env.integer("GATEWAY_PROBE_INTERVAL_SECONDS", defaults.probe_interval_seconds),
          secrets_directory: env.string("GATEWAY_SECRETS_DIRECTORY", defaults.secrets_directory),
          stdio_enabled: env.boolean("GATEWAY_STDIO_ENABLED"),
          stdio_allowed_commands: env.list("GATEWAY_STDIO_ALLOWED_COMMANDS"),
          stdio_inherit_environment: env.list("GATEWAY_STDIO_INHERIT_ENVIRONMENT", defaults.stdio_inherit_environment),
          stdio_working_directory: env.string("GATEWAY_STDIO_WORKING_DIRECTORY"),
          stdio_probe_interval_minutes: env.integer("GATEWAY_STDIO_PROBE_INTERVAL_MINUTES", defaults.stdio_probe_interval_minutes))
      end

      def working_directory = stdio_working_directory || Dir.tmpdir
    end
  end
end
