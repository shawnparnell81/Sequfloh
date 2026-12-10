using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class JinboCsaCrossRef : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "JinboPn",
                table: "part_assemblies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceFileId",
                table: "drawings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Vendor",
                table: "drawings",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_drawings_SourceFileId",
                table: "drawings",
                column: "SourceFileId");

            migrationBuilder.AddForeignKey(
                name: "FK_drawings_files_SourceFileId",
                table: "drawings",
                column: "SourceFileId",
                principalTable: "files",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_drawings_files_SourceFileId",
                table: "drawings");

            migrationBuilder.DropIndex(
                name: "IX_drawings_SourceFileId",
                table: "drawings");

            migrationBuilder.DropColumn(
                name: "JinboPn",
                table: "part_assemblies");

            migrationBuilder.DropColumn(
                name: "SourceFileId",
                table: "drawings");

            migrationBuilder.DropColumn(
                name: "Vendor",
                table: "drawings");
        }
    }
}
