# frozen_string_literal: true

module UseCases
  module AgentPackages
    module Dto
      module_function

      def package(value, deployments = [])
        { "id" => value.id, "agent" => value.name, "version" => value.version, "sha256" => value.sha256,
          "status" => value.status, "deployments" => deployments.map { |d| deployment(d) } }
      end

      def deployment(value)
        { "deploymentId" => value.id, "environment" => value.environment, "status" => value.status,
          "requestedBy" => value.requested_by, "approvedBy" => value.approved_by }
      end
    end
  end
end
