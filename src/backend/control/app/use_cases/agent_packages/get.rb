# frozen_string_literal: true

module UseCases
  module AgentPackages
    class Get
      def initialize(repository:)
        @repository = repository
      end

      def call(tenant_id:, id:)
        package = @repository.find(tenant_id, id)
        return Domain::Result.failure(Domain::Error.not_found("agent_package.not_found", "No such agent package.")) unless package

        Domain::Result.success(Dto.package(package, @repository.deployments(tenant_id, id)))
      end
    end
  end
end
