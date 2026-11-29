using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ImportUpcCustomers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_part_drawing_links",
                table: "part_drawing_links");

            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "parts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Upc",
                table: "parts",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "drawings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "drawing_revisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_part_drawing_links",
                table: "part_drawing_links",
                columns: new[] { "PartId", "DrawingId" });

            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsHidden = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_parts_SourceId",
                table: "parts",
                column: "SourceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_SourceId",
                table: "drawings",
                column: "SourceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_drawing_revisions_SourceId",
                table: "drawing_revisions",
                column: "SourceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customers_NameKey",
                table: "customers",
                column: "NameKey",
                unique: true);

            // Shawn's customers and retailers. Admin adds more under Admin > Customers.
            migrationBuilder.Sql("""
                INSERT INTO customers ("Id", "Name", "NameKey", "SortOrder", "IsHidden", "CreatedAt", "UpdatedAt") VALUES
                  (gen_random_uuid(), 'O''Reilly Auto Parts', 'o''reilly auto parts', 1, false, now(), now()),
                  (gen_random_uuid(), 'AutoZone', 'autozone', 2, false, now(), now()),
                  (gen_random_uuid(), 'NAPA', 'napa', 3, false, now(), now())
                ON CONFLICT ("NameKey") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customers");

            migrationBuilder.DropIndex(
                name: "IX_parts_SourceId",
                table: "parts");

            migrationBuilder.DropPrimaryKey(
                name: "PK_part_drawing_links",
                table: "part_drawing_links");

            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.DropIndex(
                name: "IX_drawings_SourceId",
                table: "drawings");

            migrationBuilder.DropIndex(
                name: "IX_drawing_revisions_SourceId",
                table: "drawing_revisions");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "parts");

            migrationBuilder.DropColumn(
                name: "Upc",
                table: "parts");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "drawings");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "drawing_revisions");

            migrationBuilder.AddPrimaryKey(
                name: "PK_part_drawing_links",
                table: "part_drawing_links",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey",
                unique: true);
        }
    }
}
