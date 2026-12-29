# frozen_string_literal: true

require "digest"

module Domain
  # The unio.agent-package/v1 contract. A package is untrusted: it is accepted only when its manifest
  # describes exactly the bytes that arrived.
  module AgentPackage
    CONTRACT = "unio.agent-package/v1"
    NAME = /\A[a-z0-9]+(-[a-z0-9]+)*\z/
    VERSION = /\A\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?\z/
    PATH = %r{\A(?!/)(?!.*(\A|/)\.\.?(/|\z))[A-Za-z0-9._\-/]{1,200}\z}
    ENVIRONMENTS = %w[Development Staging Production].freeze

    Package = Data.define(:id, :tenant_id, :name, :version, :sha256, :status, :created_at)
    Deployment = Data.define(:id, :tenant_id, :package_id, :environment, :status, :requested_by, :approved_by)

    module_function

    # +files+ maps each path in the archive to its bytes (manifest.json included).
    def verify(manifest, files)
      return invalid("The manifest contract must be #{CONTRACT}.") unless manifest.is_a?(Hash) && manifest["contract"] == CONTRACT

      agent = manifest["agent"]
      return invalid("The manifest needs an agent name and a semantic version.") unless
        agent.is_a?(Hash) && agent["name"].is_a?(String) && agent["name"].match?(NAME) && agent["name"].length <= 64 &&
        agent["version"].is_a?(String) && agent["version"].match?(VERSION) && agent["version"].length <= 60
      return invalid("The archive contains an unsafe path.") unless files.keys.all? { |p| p.match?(PATH) }

      listed = manifest["files"]
      return invalid("The manifest must list the files.") unless listed.is_a?(Array) && listed.any? && listed.all?(Hash)
      return invalid("The archive and the manifest list different files.") unless
        listed.map { |f| f["path"].to_s }.sort == (files.keys - [ "manifest.json" ]).sort
      return invalid("A file does not match its checksum.") unless
        listed.all? { |f| Digest::SHA256.hexdigest(files.fetch(f["path"])) == f["sha256"] }
      return invalid("The package has no #{manifest['entry']} entry file.") unless files.key?(manifest["entry"].to_s)

      Result.success
    end

    def invalid(message) = Result.failure(Error.validation("agent_package.invalid", message))
  end
end
