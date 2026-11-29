using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class PartAssemblies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "part_assemblies",
                columns: table => new
                {
                    PartId = table.Column<Guid>(type: "uuid", nullable: false),
                    OreillyPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NapaPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NapaCaPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NissanPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NapaUsPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SensenNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TopNutPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SpringPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SpringSeatPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SpringRestPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TopMountPn = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_part_assemblies", x => x.PartId);
                    table.ForeignKey(
                        name: "FK_part_assemblies_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "part_assemblies");
        }
    }
}
