using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NapaUsCaNumberFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // NAPA US and NAPA CA are separate customers (Shawn, 11/30/2026): plain NAPA keeps only the NAPA PN, when it still has the first defaults
            migrationBuilder.Sql("UPDATE customers SET \"NumberFields\"='napaPn' WHERE \"NameKey\"='napa' AND \"NumberFields\"='napaUs,napaCa,napaPn';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
