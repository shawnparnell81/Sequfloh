using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Torqd.Api.Data;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <summary>
    /// Gives the Administrator role permission to delete inspection requests.
    /// No other role is changed, and no role is created. Existing rows are left as they are.
    /// </summary>
    [DbContext(typeof(TorqdDb))]
    [Migration("20261212120000_AdministratorInspectionDelete")]
    public partial class AdministratorInspectionDelete : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO role_permissions ("RoleId", "Permission")
                SELECT r."Id", 'inspections.delete'
                FROM roles r
                WHERE lower(btrim(r."Name")) = 'administrator'
                ON CONFLICT DO NOTHING;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM role_permissions rp
                USING roles r
                WHERE rp."RoleId" = r."Id"
                  AND lower(btrim(r."Name")) = 'administrator'
                  AND rp."Permission" = 'inspections.delete';
                """);
        }
    }
}
