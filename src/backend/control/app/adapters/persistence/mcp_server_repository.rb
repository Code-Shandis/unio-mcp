# frozen_string_literal: true

module Adapters
  module Persistence
    # Tenant scoping is applied twice: an explicit tenant filter here, and Row-Level Security in the database.
    # Every write also writes the configuration snapshot to the outbox in the SAME transaction (no dual write).
    class McpServerRepository
      class StaleRecord < StandardError; end

      SORTS = {
        "name" => { name: :asc }, "-name" => { name: :desc },
        "created" => { created_at: :asc }, "-created" => { created_at: :desc },
        "status" => { status: :asc, name: :asc }, "-status" => { status: :desc, name: :asc }
      }.freeze

      COLUMNS = (Domain::McpServer::ATTRIBUTES - %i[row_version]).map(&:to_s).freeze

      def initialize(outbox:)
        @outbox = outbox
      end

      def find(tenant_id, id)
        TenantSession.with(tenant_id) do
          record = live(tenant_id).select("mcp_server.*, mcp_server.xmin::text AS row_version").find_by(id: id)
          record && to_domain(record)
        end
      end

      def name_taken?(tenant_id, name, environment)
        TenantSession.with(tenant_id) { live(tenant_id).exists?(name: name, environment: environment) }
      end

      # Returns [servers, total_count].
      def list(tenant_id, search:, environment:, status:, sort:, page:, page_size:)
        TenantSession.with(tenant_id) do
          scope = live(tenant_id)
          unless search.to_s.strip.empty?
            term = "%#{ApplicationRecord.sanitize_sql_like(search.strip)}%"
            scope = scope.where("name ILIKE :term OR description ILIKE :term", term: term)
          end
          scope = scope.where(environment: environment) if environment
          scope = scope.where(status: status) if status

          total = scope.count
          records = scope.order(SORTS.fetch(sort || "name")).offset((page - 1) * page_size).limit(page_size)
          [ records.map { |r| to_domain(r) }, total ]
        end
      end

      def add(server)
        TenantSession.with(server.tenant_id) do
          McpServerRecord.insert!(attributes_of(server))
          @outbox.enqueue_config(server)
        end
      end

      # Optimistic concurrency on PostgreSQL's xmin system column.
      def save(server)
        TenantSession.with(server.tenant_id) do
          updated = McpServerRecord
            .where(id: server.id, tenant_id: server.tenant_id)
            .where("mcp_server.xmin = ?::xid", server.row_version)
            .update_all(attributes_of(server).except("id", "tenant_id"))
          raise StaleRecord, "mcp_server #{server.id} was modified concurrently." if updated.zero?

          @outbox.enqueue_config(server)
        end
      end

      private

      def live(tenant_id) = McpServerRecord.where(tenant_id: tenant_id, deleted_at: nil)

      def attributes_of(server)
        COLUMNS.to_h { |column| [ column, server.public_send(column) ] }
      end

      def to_domain(record)
        attributes = COLUMNS.to_h { |column| [ column.to_sym, record[column] ] }
        attributes[:row_version] = record["row_version"] if record.has_attribute?("row_version")
        Domain::McpServer.new(**attributes)
      end
    end
  end
end
