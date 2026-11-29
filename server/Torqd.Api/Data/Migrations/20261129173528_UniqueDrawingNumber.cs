using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class UniqueDrawingNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey");
        }
    }
}
