using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkInstructionFolders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Additive only: a new folder table and a nullable FolderId. Existing work instruction rows are not updated.
            migrationBuilder.AddColumn<Guid>(
                name: "FolderId",
                table: "work_instructions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "work_instruction_folders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_instruction_folders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_instruction_folders_work_instruction_folders_ParentId",
                        column: x => x.ParentId,
                        principalTable: "work_instruction_folders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_instructions_FolderId",
                table: "work_instructions",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_work_instruction_folders_ParentId_NameKey",
                table: "work_instruction_folders",
                columns: new[] { "ParentId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_work_instructions_work_instruction_folders_FolderId",
                table: "work_instructions",
                column: "FolderId",
                principalTable: "work_instruction_folders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_work_instructions_work_instruction_folders_FolderId",
                table: "work_instructions");

            migrationBuilder.DropTable(
                name: "work_instruction_folders");

            migrationBuilder.DropIndex(
                name: "IX_work_instructions_FolderId",
                table: "work_instructions");

            migrationBuilder.DropColumn(
                name: "FolderId",
                table: "work_instructions");
        }
    }
}
