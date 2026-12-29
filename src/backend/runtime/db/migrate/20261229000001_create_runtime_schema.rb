# frozen_string_literal: true

# Baseline of the Runtime-plane schema. Idempotent, so a database created by the earlier .NET implementation is
# adopted in place, keeping its data.
class CreateRuntimeSchema < ActiveRecord::Migration[8.1]
  def up
    execute <<~SQL
      CREATE SCHEMA IF NOT EXISTS runtime;

      CREATE TABLE IF NOT EXISTS runtime.inbox_message (
        message_id uuid NOT NULL CONSTRAINT pk_inbox_message PRIMARY KEY,
        type character varying(100) NOT NULL,
        processed_at timestamptz NOT NULL
      );

      CREATE TABLE IF NOT EXISTS runtime.mcp_server_config (
        server_id uuid NOT NULL CONSTRAINT pk_mcp_server_config PRIMARY KEY,
        tenant_id uuid NOT NULL,
        config_version bigint NOT NULL,
        removed boolean NOT NULL,
        enabled boolean NOT NULL,
        name character varying(120) NOT NULL,
        transport character varying(32) NOT NULL,
        hosting_mode character varying(32) NOT NULL,
        environment character varying(32) NOT NULL,
        endpoint character varying(2048),
        command character varying(500),
        arguments jsonb NOT NULL,
        connect_timeout_seconds integer NOT NULL,
        max_retries integer NOT NULL,
        credential_secret_ref character varying(300),
        received_at timestamptz NOT NULL
      );
      CREATE INDEX IF NOT EXISTS ix_mcp_server_config_tenant_id_enabled ON runtime.mcp_server_config (tenant_id, enabled);

      CREATE TABLE IF NOT EXISTS runtime.outbox_message (
        id uuid NOT NULL CONSTRAINT pk_outbox_message PRIMARY KEY,
        tenant_id uuid NOT NULL,
        type character varying(100) NOT NULL,
        version integer NOT NULL,
        routing_key character varying(150) NOT NULL,
        payload jsonb NOT NULL,
        correlation_id character varying(100) NOT NULL,
        occurred_at timestamptz NOT NULL,
        published_at timestamptz,
        attempts integer NOT NULL,
        last_error character varying(500)
      );
      CREATE INDEX IF NOT EXISTS ix_runtime_outbox_unpublished ON runtime.outbox_message (occurred_at) WHERE published_at IS NULL;

      CREATE TABLE IF NOT EXISTS runtime.mcp_server_health (
        server_id uuid NOT NULL CONSTRAINT pk_mcp_server_health PRIMARY KEY,
        tenant_id uuid NOT NULL,
        config_version bigint NOT NULL,
        status character varying(32) NOT NULL,
        error character varying(500),
        tool_count integer NOT NULL,
        latency_ms bigint NOT NULL,
        checked_at timestamptz NOT NULL,
        reported_at timestamptz
      );

      CREATE TABLE IF NOT EXISTS runtime.mcp_server_catalog (
        server_id uuid NOT NULL CONSTRAINT pk_mcp_server_catalog PRIMARY KEY,
        tenant_id uuid NOT NULL,
        config_version bigint NOT NULL,
        content_hash character varying(64) NOT NULL,
        protocol_version character varying(40),
        server_name character varying(200),
        server_version character varying(100),
        tools jsonb NOT NULL,
        resources jsonb NOT NULL,
        prompts jsonb NOT NULL,
        discovered_at timestamptz NOT NULL,
        reported_at timestamptz
      );

      -- Plane boundary: unio_runtime gets schema "runtime" ONLY, never anything in "public" (control data).
      DO $$ BEGIN
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_runtime') THEN
          GRANT USAGE ON SCHEMA runtime TO unio_runtime;
          GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA runtime TO unio_runtime;
          ALTER DEFAULT PRIVILEGES IN SCHEMA runtime GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO unio_runtime;
        END IF;
      END $$;
    SQL
  end

  def down
    execute "DROP SCHEMA runtime CASCADE"
  end
end
