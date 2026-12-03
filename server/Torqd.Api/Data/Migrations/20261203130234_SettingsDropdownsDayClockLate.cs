using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SettingsDropdownsDayClockLate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DocumentType",
                table: "work_instructions",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InstructionType",
                table: "work_instructions",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AutoClosed",
                table: "day_clock",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "WorkingLate",
                table: "day_clock",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "dropdown_lists",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    BuiltIn = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dropdown_lists", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "dropdown_values",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ListId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dropdown_values", x => x.Id);
                    table.ForeignKey(
                        name: "FK_dropdown_values_dropdown_lists_ListId",
                        column: x => x.ListId,
                        principalTable: "dropdown_lists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dropdown_lists_Key",
                table: "dropdown_lists",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_dropdown_values_ListId_Seq",
                table: "dropdown_values",
                columns: new[] { "ListId", "Seq" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dropdown_values");

            migrationBuilder.DropTable(
                name: "dropdown_lists");

            migrationBuilder.DropColumn(
                name: "DocumentType",
                table: "work_instructions");

            migrationBuilder.DropColumn(
                name: "InstructionType",
                table: "work_instructions");

            migrationBuilder.DropColumn(
                name: "AutoClosed",
                table: "day_clock");

            migrationBuilder.DropColumn(
                name: "WorkingLate",
                table: "day_clock");
        }
    }
}
