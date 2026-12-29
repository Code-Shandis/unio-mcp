# frozen_string_literal: true

# Baseline of the Control-plane schema (public). Every statement is idempotent so that a database created by the
# earlier .NET implementation is adopted in place, keeping its data.
class CreateControlSchema < ActiveRecord::Migration[8.1]
  TENANT_TABLES = %w[mcp_server runtime_server_state runtime_server_health runtime_server_catalog].freeze

  def up
    execute <<~SQL
      CREATE TABLE IF NOT EXISTS mcp_server (
        id uuid NOT NULL CONSTRAINT pk_mcp_server PRIMARY KEY,
        tenant_id uuid NOT NULL,
        name character varying(120) NOT NULL,
        description character varying(2000),
        transport character varying(32) NOT NULL,
        hosting_mode character varying(32) NOT NULL,
        environment character varying(32) NOT NULL,
        status character varying(32) NOT NULL,
        "group" character varying(80),
        endpoint character varying(2048),
        command character varying(500),
        arguments jsonb NOT NULL,
        tags jsonb NOT NULL,
        connect_timeout_seconds integer NOT NULL,
        max_retries integer NOT NULL,
        credential_secret_ref character varying(300),
        config_version bigint NOT NULL DEFAULT 1,
        created_at timestamptz NOT NULL,
        updated_at timestamptz NOT NULL,
        deleted_at timestamptz
      );
      ALTER TABLE mcp_server ADD COLUMN IF NOT EXISTS config_version bigint NOT NULL DEFAULT 1;

      -- Unique among live servers only, so soft-deleted names can be reused.
      CREATE UNIQUE INDEX IF NOT EXISTS ix_mcp_server_tenant_id_environment_name
        ON mcp_server (tenant_id, environment, name) WHERE deleted_at IS NULL;
      CREATE INDEX IF NOT EXISTS ix_mcp_server_tenant_id_status ON mcp_server (tenant_id, status);

      CREATE TABLE IF NOT EXISTS outbox_message (
        id uuid NOT NULL CONSTRAINT pk_outbox_message PRIMARY KEY,
        tenant_id uuid NOT NULL,
        type character varying(100) NOT NULL,
        version integer NOT NULL,
        routing_key character varying(150) NOT NULL,
        payload jsonb NOT NULL,
        correlation_id character varying(100) NOT NULL,
        trace_parent character varying(100),
        occurred_at timestamptz NOT NULL,
        published_at timestamptz,
        attempts integer NOT NULL,
        last_error character varying(500)
      );
      CREATE INDEX IF NOT EXISTS ix_outbox_unpublished ON outbox_message (occurred_at) WHERE published_at IS NULL;

      CREATE TABLE IF NOT EXISTS control_inbox_message (
        message_id uuid NOT NULL CONSTRAINT pk_control_inbox_message PRIMARY KEY,
        type character varying(100) NOT NULL,
        processed_at timestamptz NOT NULL
      );

      CREATE TABLE IF NOT EXISTS runtime_server_state (
        server_id uuid NOT NULL CONSTRAINT pk_runtime_server_state PRIMARY KEY,
        tenant_id uuid NOT NULL,
        acked_config_version bigint NOT NULL,
        outcome character varying(20) NOT NULL,
        runtime_instance_id uuid NOT NULL,
        acked_at timestamptz NOT NULL
      );

      CREATE TABLE IF NOT EXISTS runtime_worker (
        instance_id uuid NOT NULL CONSTRAINT pk_runtime_worker PRIMARY KEY,
        role character varying(50) NOT NULL,
        build_version character varying(50) NOT NULL,
        started_at timestamptz NOT NULL,
        reported_at timestamptz NOT NULL,
        last_seen_at timestamptz NOT NULL,
        broker_connected boolean NOT NULL,
        configured_servers integer NOT NULL
      );

      CREATE TABLE IF NOT EXISTS runtime_server_health (
        server_id uuid NOT NULL CONSTRAINT pk_runtime_server_health PRIMARY KEY,
        tenant_id uuid NOT NULL,
        config_version bigint NOT NULL,
        status character varying(32) NOT NULL,
        error character varying(500),
        tool_count integer NOT NULL,
        latency_ms bigint NOT NULL,
        checked_at timestamptz NOT NULL,
        received_at timestamptz NOT NULL
      );

      CREATE TABLE IF NOT EXISTS runtime_server_catalog (
        server_id uuid NOT NULL CONSTRAINT pk_runtime_server_catalog PRIMARY KEY,
        tenant_id uuid NOT NULL,
        config_version bigint NOT NULL,
        protocol_version character varying(40),
        server_name character varying(200),
        server_version character varying(100),
        tools jsonb NOT NULL,
        resources jsonb NOT NULL,
        prompts jsonb NOT NULL,
        discovered_at timestamptz NOT NULL,
        received_at timestamptz NOT NULL
      );
    SQL

    # Defence in depth: Row-Level Security. FORCE applies the policy to the table owner too.
    # The session variable is set by Adapters::Persistence::TenantSession; unset => no rows.
    TENANT_TABLES.each do |table|
      execute <<~SQL
        ALTER TABLE #{table} ENABLE ROW LEVEL SECURITY;
        ALTER TABLE #{table} FORCE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS tenant_isolation ON #{table};
        CREATE POLICY tenant_isolation ON #{table}
          USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
          WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
      SQL
    end

    # Least privilege: DML only, and DELETE only where the application or the retention job needs it.
    execute <<~SQL
      DO $$ BEGIN
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
          GRANT SELECT, INSERT, UPDATE, DELETE ON mcp_server, outbox_message, runtime_worker TO unio_app;
          GRANT SELECT, INSERT, DELETE ON control_inbox_message TO unio_app;
          GRANT SELECT, INSERT, UPDATE ON runtime_server_state, runtime_server_health, runtime_server_catalog TO unio_app;
        END IF;
      END $$;
    SQL
  end

  def down
    drop_table :runtime_server_catalog
    drop_table :runtime_server_health
    drop_table :runtime_worker
    drop_table :runtime_server_state
    drop_table :control_inbox_message
    drop_table :outbox_message
    drop_table :mcp_server
  end
end
