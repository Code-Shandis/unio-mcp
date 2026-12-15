using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mcp_server",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    transport = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    hosting_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    group = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    command = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    arguments = table.Column<string>(type: "jsonb", nullable: false),
                    tags = table.Column<string>(type: "jsonb", nullable: false),
                    connect_timeout_seconds = table.Column<int>(type: "integer", nullable: false),
                    max_retries = table.Column<int>(type: "integer", nullable: false),
                    credential_secret_ref = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mcp_server", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mcp_server_tenant_id_environment_name",
                table: "mcp_server",
                columns: new[] { "tenant_id", "environment", "name" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_mcp_server_tenant_id_status",
                table: "mcp_server",
                columns: new[] { "tenant_id", "status" });

            // Defence in depth: PostgreSQL Row-Level Security. FORCE applies the policy to the table owner too.
            // The application session variable is set by TenantConnectionInterceptor; unset/nil => no rows.
            migrationBuilder.Sql("""
                ALTER TABLE mcp_server ENABLE ROW LEVEL SECURITY;
                ALTER TABLE mcp_server FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON mcp_server
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);

            // Least privilege: the runtime role gets DML only. It is created by the environment (see infrastructure/docker/postgres-init.sql).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
                    GRANT SELECT, INSERT, UPDATE, DELETE ON mcp_server TO unio_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mcp_server");
        }
    }
}
