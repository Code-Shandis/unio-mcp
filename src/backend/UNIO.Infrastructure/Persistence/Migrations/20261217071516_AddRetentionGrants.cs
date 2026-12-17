using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UNIO.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetentionGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Retention job (RetentionService) prunes bookkeeping tables; unio_app needs DELETE on exactly these.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
                    GRANT DELETE ON outbox_message, control_inbox_message, runtime_worker TO unio_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'unio_app') THEN
                    REVOKE DELETE ON outbox_message, control_inbox_message, runtime_worker FROM unio_app;
                  END IF;
                END $$;
                """);
        }
    }
}
