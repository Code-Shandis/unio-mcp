# frozen_string_literal: true

# Agent registry: packages built by UNIO Agent Factory and the environments they are approved for.
class CreateAgentRegistry < ActiveRecord::Migration[8.1]
  def up
    execute <<~SQL
      CREATE TABLE IF NOT EXISTS agent_package (
        id uuid NOT NULL CONSTRAINT pk_agent_package PRIMARY KEY,
        tenant_id uuid NOT NULL,
        name character varying(64) NOT NULL,
        version character varying(60) NOT NULL,
        sha256 character varying(64) NOT NULL,
        manifest jsonb NOT NULL,
        content bytea NOT NULL,
        status character varying(32) NOT NULL,
        idempotency_key character varying(200) NOT NULL,
        submitted_by character varying(200) NOT NULL,
        created_at timestamptz NOT NULL
      );
      CREATE UNIQUE INDEX IF NOT EXISTS ix_agent_package_version ON agent_package (tenant_id, name, version);
      CREATE UNIQUE INDEX IF NOT EXISTS ix_agent_package_idempotency ON agent_package (tenant_id, idempotency_key);

      CREATE TABLE IF NOT EXISTS agent_deployment (
        id uuid NOT NULL CONSTRAINT pk_agent_deployment PRIMARY KEY,
        tenant_id uuid NOT NULL,
        package_id uuid NOT NULL CONSTRAINT fk_agent_deployment_package REFERENCES agent_package (id),
        environment character varying(32) NOT NULL,
        status character varying(32) NOT NULL,
        requested_by character varying(200) NOT NULL,
        approved_by character varying(200),
        created_at timestamptz NOT NULL,
        updated_at timestamptz NOT NULL
      );
      CREATE UNIQUE INDEX IF NOT EXISTS ix_agent_deployment_environment ON agent_deployment (tenant_id, package_id, environment);
    SQL

    %w[agent_package agent_deployment].each do |table|
      execute <<~SQL
        ALTER TABLE #{table} ENABLE ROW LEVEL SECURITY;
        ALTER TABLE #{table} FORCE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS tenant_isolation ON #{table};
        CREATE POLICY tenant_isolation ON #{table}
          USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
          WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
      SQL
    end

    # Packages are immutable: no UPDATE of content and no DELETE.
    execute <<~SQL
      DO $$ BEGIN
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
          GRANT SELECT, INSERT ON agent_package TO unio_app;
          GRANT SELECT, INSERT, UPDATE ON agent_deployment TO unio_app;
        END IF;
      END $$;
    SQL
  end

  def down
    drop_table :agent_deployment
    drop_table :agent_package
  end
end
