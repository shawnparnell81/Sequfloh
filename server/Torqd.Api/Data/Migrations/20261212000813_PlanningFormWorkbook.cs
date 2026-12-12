using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PlanningFormWorkbook : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Workbook",
                table: "ppap_submissions",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Workbook",
                table: "pfmeas",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Workbook",
                table: "control_plans",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Workbook",
                table: "apqp_projects",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Workbook",
                table: "ppap_submissions");

            migrationBuilder.DropColumn(
                name: "Workbook",
                table: "pfmeas");

            migrationBuilder.DropColumn(
                name: "Workbook",
                table: "control_plans");

            migrationBuilder.DropColumn(
                name: "Workbook",
                table: "apqp_projects");
        }
    }
}
