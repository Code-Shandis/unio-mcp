# frozen_string_literal: true

module UseCases
  module AgentPackages
    class ApproveDeployment
      def initialize(repository:, webhook:, clock:)
        @repository = repository
        @webhook = webhook
        @clock = clock
      end

      def call(tenant_id:, subject:, package_id:, deployment_id:)
        deployment = @repository.find_deployment(tenant_id, package_id, deployment_id)
        return Domain::Result.failure(Domain::Error.not_found("agent_deployment.not_found", "No such deployment.")) unless deployment
        return conflict("Someone other than the requester must approve.") if deployment.requested_by == subject
        return conflict("This deployment is not waiting for approval.") unless
          @repository.approve(tenant_id, deployment_id, approver: subject, now: @clock.call)

        @webhook.notify(package_id, "#{deployment.environment}:approved")
        Domain::Result.success(Dto.deployment(@repository.find_deployment(tenant_id, package_id, deployment_id)))
      end

      private

      def conflict(message) = Domain::Result.failure(Domain::Error.conflict("agent_deployment.state", message))
    end
  end
end
