using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Torqd.Api.Data;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <summary>
    /// Gives the Administrator role the NCR permissions, the same way it already has the others.
    /// No other role is changed, and no role is created.
    /// </summary>
    [DbContext(typeof(TorqdDb))]
    [Migration("20261209010000_AdministratorNcrPermissions")]
    public partial class AdministratorNcrPermissions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO role_permissions ("RoleId", "Permission")
                SELECT r."Id", p.perm
                FROM roles r
                CROSS JOIN (VALUES
                    ('ncr.view'),
                    ('ncr.create'),
                    ('ncr.edit'),
                    ('ncr.decide'),
                    ('ncr.delete')
                ) AS p(perm)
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
                  AND rp."Permission" IN ('ncr.view', 'ncr.create', 'ncr.edit', 'ncr.decide', 'ncr.delete');
                """);
        }
    }
}
