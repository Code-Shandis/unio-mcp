using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRuntimeServerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "runtime_server_catalog",
                columns: table => new
                {
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    config_version = table.Column<long>(type: "bigint", nullable: false),
                    protocol_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    server_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    server_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tools = table.Column<string>(type: "jsonb", nullable: false),
                    resources = table.Column<string>(type: "jsonb", nullable: false),
                    prompts = table.Column<string>(type: "jsonb", nullable: false),
                    discovered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_runtime_server_catalog", x => x.server_id);
                });
            migrationBuilder.Sql("""
                ALTER TABLE runtime_server_catalog ENABLE ROW LEVEL SECURITY;
                ALTER TABLE runtime_server_catalog FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON runtime_server_catalog
                    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
                """);
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON runtime_server_catalog TO unio_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "runtime_server_catalog");
        }
    }
}
