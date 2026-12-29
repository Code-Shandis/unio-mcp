# frozen_string_literal: true

require "digest"
require "securerandom"

module UseCases
  module AgentPackages
    # Registers a package. Idempotent per tenant and key; a version can never be replaced by different content.
    class Submit
      MAX_ARCHIVE = 10 * 1024 * 1024

      def initialize(repository:, archive:, clock:)
        @repository = repository
        @archive = archive
        @clock = clock
      end

      # Returns a Result of [dto, created?].
      def call(tenant_id:, subject:, idempotency_key:, content:, sha256:, manifest:)
        return invalid("An Idempotency-Key header of 8 to 200 characters is required.") unless
          idempotency_key.to_s.length.between?(8, 200)
        return invalid("The package is empty or larger than 10 MB.") if content.to_s.empty? || content.bytesize > MAX_ARCHIVE
        return invalid("sha256 does not match the package.") unless Digest::SHA256.hexdigest(content) == sha256

        previous = @repository.find_by_key(tenant_id, idempotency_key)
        if previous
          return previous.sha256 == sha256 ? done(previous, false) : conflict("That Idempotency-Key was used for a different package.")
        end

        files, inside = @archive.read(content)
        return invalid("The archive cannot be read safely.") unless files

        checked = Domain::AgentPackage.verify(inside, files)
        return checked if checked.failure?

        # The request manifest may add facts (owner, evidence) but must agree with the sealed one.
        return invalid("The manifest does not match the package.") unless
          manifest.is_a?(Hash) && manifest.slice(*inside.keys) == inside

        name, version = inside["agent"].values_at("name", "version")
        existing = @repository.find_by_version(tenant_id, name, version)
        if existing
          return existing.sha256 == sha256 ? done(existing, false) : conflict("#{name} #{version} already exists with different content.")
        end

        package = Domain::AgentPackage::Package.new(id: SecureRandom.uuid, tenant_id: tenant_id, name: name, version: version,
          sha256: sha256, status: "registered", created_at: @clock.call)
        @repository.add(package, manifest: manifest, content: content, idempotency_key: idempotency_key, submitted_by: subject)
        done(package, true)
      end

      private

      def done(package, created) = Domain::Result.success([ Dto.package(package), created ])
      def invalid(message) = Domain::AgentPackage.invalid(message)
      def conflict(message) = Domain::Result.failure(Domain::Error.conflict("agent_package.conflict", message))
    end
  end
end
