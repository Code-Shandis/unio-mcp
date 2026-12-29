# frozen_string_literal: true

module Adapters
  module Gateway
    # Resolves a credential REFERENCE (env:NAME or file:NAME) to its secret inside the runtime. Control only ever
    # stores the reference, so the secret never travels through the database, the broker or the API.
    # Lookups are namespaced by tenant: a tenant can never name an arbitrary variable or file of the runtime.
    class SecretResolver
      Result = Data.define(:value, :error) do
        def ok? = error.nil?
      end

      ENV_PREFIX = "UNIO_SECRET_"
      MAX_BYTES = 8 * 1024
      REFERENCE = /\A(env|file):([A-Za-z0-9._-]{1,100})\z/
      ENV_NAME = /\A[A-Za-z0-9_]{1,100}\z/
      FILE_NAME = /\A[A-Za-z0-9][A-Za-z0-9._-]{0,99}\z/

      def self.env_var_for(tenant_id, name) = "#{ENV_PREFIX}#{tenant_id.delete('-')}_#{name}".upcase

      def initialize(directory:, env: ENV)
        @directory = directory
        @env = env
      end

      # Errors name the reference only, never a value or a path outside the secrets directory.
      def resolve(tenant_id, reference)
        match = REFERENCE.match(reference.to_s)
        return fail_with("Credential reference must look like env:NAME or file:NAME.") unless match

        kind, name = match.captures
        kind == "env" ? from_env(tenant_id, name, reference) : from_file(tenant_id, name, reference)
      end

      private

      def from_env(tenant_id, name, reference)
        return fail_with("Environment secret names may contain only letters, digits and underscores.") unless name.match?(ENV_NAME)

        value = @env[self.class.env_var_for(tenant_id, name)].to_s
        value.empty? ? missing(reference) : Result.new(value: value.strip, error: nil)
      end

      def from_file(tenant_id, name, reference)
        return fail_with("Invalid secret file name.") unless name.match?(FILE_NAME) && !name.include?("..")

        directory = File.expand_path(tenant_id.delete("-"), @directory)
        path = File.expand_path(name, directory)
        # Defence in depth beyond the name pattern.
        return fail_with("Invalid secret file name.") unless path.start_with?(directory + File::SEPARATOR)
        return missing(reference) unless File.file?(path)
        return fail_with("Secret '#{reference}' is larger than #{MAX_BYTES} bytes.") if File.size(path) > MAX_BYTES

        text = File.read(path, encoding: Encoding::UTF_8).scrub.strip
        text.empty? ? fail_with("Secret '#{reference}' is empty.") : Result.new(value: text, error: nil)
      rescue SystemCallError
        fail_with("Secret '#{reference}' could not be read.")
      end

      def missing(reference) = fail_with("Secret '#{reference}' is not provisioned for this tenant.")
      def fail_with(error) = Result.new(value: nil, error: error)
    end
  end
end
