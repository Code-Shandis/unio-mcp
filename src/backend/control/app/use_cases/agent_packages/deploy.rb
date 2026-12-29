# frozen_string_literal: true

require "securerandom"

module UseCases
  module AgentPackages
    # Records that a package may run in an environment. Production waits for a second person.
    class Deploy
      def initialize(repository:, webhook:, clock:)
        @repository = repository
        @webhook = webhook
        @clock = clock
      end

      def call(tenant_id:, subject:, package_id:, environment:)
        package = @repository.find(tenant_id, package_id)
        return Domain::Result.failure(Domain::Error.not_found("agent_package.not_found", "No such agent package.")) unless package
        return Domain::AgentPackage.invalid("environment must be #{Domain::AgentPackage::ENVIRONMENTS.join(', ')}.") unless
          Domain::AgentPackage::ENVIRONMENTS.include?(environment)

        existing = @repository.deployments(tenant_id, package_id).find { |d| d.environment == environment }
        return Domain::Result.success(Dto.deployment(existing)) if existing

        deployment = Domain::AgentPackage::Deployment.new(id: SecureRandom.uuid, tenant_id: tenant_id, package_id: package_id,
          environment: environment, status: environment == "Production" ? "pending_approval" : "approved",
          requested_by: subject, approved_by: nil)
        @repository.add_deployment(deployment, now: @clock.call)
        @webhook.notify(package_id, "#{environment}:#{deployment.status}")
        Domain::Result.success(Dto.deployment(deployment))
      end
    end
  end
end
