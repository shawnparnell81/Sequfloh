using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChangeHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Changes",
                table: "audit_entries",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParentId",
                table: "audit_entries",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ParentType",
                table: "audit_entries",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_EntityType_EntityId",
                table: "audit_entries",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_ParentType_ParentId",
                table: "audit_entries",
                columns: new[] { "ParentType", "ParentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_audit_entries_EntityType_EntityId",
                table: "audit_entries");

            migrationBuilder.DropIndex(
                name: "IX_audit_entries_ParentType_ParentId",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "Changes",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "audit_entries");

            migrationBuilder.DropColumn(
                name: "ParentType",
                table: "audit_entries");
        }
    }
}
