using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class CustomerNumberFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NumberFields",
                table: "customers",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            // the obvious defaults for the customers already on the list; Admin changes them on the customer list
            migrationBuilder.Sql("""
                UPDATE customers SET "NumberFields" = 'orNumber' WHERE "NameKey" = 'o''reilly auto parts' AND "NumberFields" IS NULL;
                UPDATE customers SET "NumberFields" = 'napaUs,napaCa,napaPn' WHERE "NameKey" = 'napa' AND "NumberFields" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NumberFields",
                table: "customers");
        }
    }
}
