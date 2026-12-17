using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Runtime.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mcp_server_catalog",
                schema: "runtime",
                columns: table => new
                {
                    server_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    config_version = table.Column<long>(type: "bigint", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    protocol_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    server_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    server_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    tools = table.Column<string>(type: "jsonb", nullable: false),
                    resources = table.Column<string>(type: "jsonb", nullable: false),
                    prompts = table.Column<string>(type: "jsonb", nullable: false),
                    discovered_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    reported_at = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mcp_server_catalog", x => x.server_id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mcp_server_catalog",
                schema: "runtime");
        }
    }
}
