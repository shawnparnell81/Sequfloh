using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <summary>
    /// Adds "Edit filled forms" (forms.filled.edit) to every role that can already manage roles, so the person who runs Admin isn't locked out.
    /// No role is created and no role name is checked. Data only; the model is unchanged.
    /// </summary>
    [DbContext(typeof(TorqdDb))]
    [Migration("20261203130000_FilledFormsEditPermission")]
    public partial class FilledFormsEditPermission : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"INSERT INTO role_permissions (""RoleId"", ""Permission"")
SELECT rp.""RoleId"", 'forms.filled.edit' FROM role_permissions rp WHERE rp.""Permission"" = 'roles.manage'
ON CONFLICT DO NOTHING;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
