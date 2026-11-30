using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NissanNumberFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nissan was added with no number column ticked; give it its own Nissan number only when it has none
            migrationBuilder.Sql("UPDATE customers SET \"NumberFields\"='nissanVa' WHERE \"NameKey\"='nissan' AND (\"NumberFields\" IS NULL OR \"NumberFields\"='');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
