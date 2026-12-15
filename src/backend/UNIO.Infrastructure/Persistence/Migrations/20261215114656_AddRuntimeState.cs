using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRuntimeState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "control_inbox_message",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_control_inbox_message", x => x.message_id);
                });

            migrationBuilder.CreateTable(
                name: "runtime_server_state",
                columns: table => new
                {
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    acked_config_version = table.Column<long>(type: "bigint", nullable: false),
                    outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    runtime_instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    acked_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_runtime_server_state", x => x.server_id);
                });

            migrationBuilder.CreateTable(
                name: "runtime_worker",
                columns: table => new
                {
                    instance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    build_version = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    reported_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    broker_connected = table.Column<bool>(type: "boolean", nullable: false),
                    configured_servers = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_runtime_worker", x => x.instance_id);
                });

            // Tenant isolation for the acknowledgement read model: same policy as mcp_server (fail closed without app.tenant_id).
            migrationBuilder.Sql("""
                ALTER TABLE runtime_server_state ENABLE ROW LEVEL SECURITY;
                ALTER TABLE runtime_server_state FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON runtime_server_state
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON runtime_server_state, runtime_worker TO unio_app;
                    GRANT SELECT, INSERT ON control_inbox_message TO unio_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "control_inbox_message");

            migrationBuilder.DropTable(
                name: "runtime_server_state");

            migrationBuilder.DropTable(
                name: "runtime_worker");
        }
    }
}
