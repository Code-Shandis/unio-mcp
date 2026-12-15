using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Runtime.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitRuntime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "runtime");

            migrationBuilder.CreateTable(
                name: "inbox_message",
                schema: "runtime",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_message", x => x.message_id);
                });

            migrationBuilder.CreateTable(
                name: "mcp_server_config",
                schema: "runtime",
                columns: table => new
                {
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    config_version = table.Column<long>(type: "bigint", nullable: false),
                    removed = table.Column<bool>(type: "boolean", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    transport = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    hosting_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    command = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    arguments = table.Column<string>(type: "jsonb", nullable: false),
                    connect_timeout_seconds = table.Column<int>(type: "integer", nullable: false),
                    max_retries = table.Column<int>(type: "integer", nullable: false),
                    credential_secret_ref = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    received_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mcp_server_config", x => x.server_id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mcp_server_config_tenant_id_enabled",
                schema: "runtime",
                table: "mcp_server_config",
                columns: new[] { "tenant_id", "enabled" });

            // Plane boundary: the runtime role owns access to schema "runtime" ONLY. It is never granted anything in
            // schema "public" (control data), so a compromised worker cannot read or modify control-plane records.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_runtime') THEN
                    GRANT USAGE ON SCHEMA runtime TO unio_runtime;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA runtime TO unio_runtime;
                    ALTER DEFAULT PRIVILEGES IN SCHEMA runtime GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO unio_runtime;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inbox_message",
                schema: "runtime");

            migrationBuilder.DropTable(
                name: "mcp_server_config",
                schema: "runtime");
        }
    }
}
