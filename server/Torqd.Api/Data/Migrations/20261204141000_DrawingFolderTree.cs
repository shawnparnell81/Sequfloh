using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class DrawingFolderTree : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nested drawing folders: a folder can be inside another folder, like the drawing folders on disk.
            migrationBuilder.AddColumn<Guid>(
                name: "ParentId",
                table: "drawing_folders",
                type: "uuid",
                nullable: true);

            migrationBuilder.DropIndex(
                name: "IX_drawing_folders_NameKey",
                table: "drawing_folders");

            migrationBuilder.CreateIndex(
                name: "IX_drawing_folders_ParentId_NameKey",
                table: "drawing_folders",
                columns: new[] { "ParentId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_drawing_folders_drawing_folders_ParentId",
                table: "drawing_folders",
                column: "ParentId",
                principalTable: "drawing_folders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // The same file name can be in two folders on disk, so drawing numbers are no longer unique.
            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_drawing_folders_drawing_folders_ParentId",
                table: "drawing_folders");

            migrationBuilder.DropIndex(
                name: "IX_drawing_folders_ParentId_NameKey",
                table: "drawing_folders");

            migrationBuilder.DropColumn(
                name: "ParentId",
                table: "drawing_folders");

            migrationBuilder.CreateIndex(
                name: "IX_drawing_folders_NameKey",
                table: "drawing_folders",
                column: "NameKey",
                unique: true);

            migrationBuilder.DropIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings");

            migrationBuilder.CreateIndex(
                name: "IX_drawings_NumberKey",
                table: "drawings",
                column: "NumberKey",
                unique: true);
        }
    }
}
