# frozen_string_literal: true

module Adapters
  module Persistence
    # Scoped twice, like the server registry: an explicit tenant filter and Row-Level Security.
    class AgentPackageRepository
      COLUMNS = %w[id tenant_id name version sha256 status created_at].freeze

      def find(tenant_id, id)
        TenantSession.with(tenant_id) { one(tenant_id, id: id) }
      end

      def find_by_key(tenant_id, key)
        TenantSession.with(tenant_id) { one(tenant_id, idempotency_key: key) }
      end

      def find_by_version(tenant_id, name, version)
        TenantSession.with(tenant_id) { one(tenant_id, name: name, version: version) }
      end

      def add(package, manifest:, content:, idempotency_key:, submitted_by:)
        TenantSession.with(package.tenant_id) do
          AgentPackageRecord.insert!(package.to_h.stringify_keys.merge(
            "manifest" => manifest, "content" => content, "idempotency_key" => idempotency_key, "submitted_by" => submitted_by))
        end
      end

      def deployments(tenant_id, package_id)
        TenantSession.with(tenant_id) do
          AgentDeploymentRecord.where(tenant_id: tenant_id, package_id: package_id).order(:created_at).map { |r| deployment(r) }
        end
      end

      def find_deployment(tenant_id, package_id, id)
        deployments(tenant_id, package_id).find { |d| d.id == id }
      end

      def add_deployment(value, now:)
        TenantSession.with(value.tenant_id) do
          AgentDeploymentRecord.insert!(value.to_h.stringify_keys.merge("created_at" => now, "updated_at" => now))
        end
      end

      # Returns false when the deployment was no longer pending.
      def approve(tenant_id, id, approver:, now:)
        TenantSession.with(tenant_id) do
          AgentDeploymentRecord.where(tenant_id: tenant_id, id: id, status: "pending_approval")
            .update_all(status: "approved", approved_by: approver, updated_at: now).positive?
        end
      end

      private

      def one(tenant_id, **filter)
        record = AgentPackageRecord.where(tenant_id: tenant_id, **filter).select(COLUMNS).first
        record && Domain::AgentPackage::Package.new(**COLUMNS.to_h { |c| [ c.to_sym, record[c] ] })
      end

      def deployment(record)
        Domain::AgentPackage::Deployment.new(**Domain::AgentPackage::Deployment.members.to_h { |m| [ m, record[m.to_s] ] })
      end
    end
  end
end
