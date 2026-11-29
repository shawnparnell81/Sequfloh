using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Forms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_work_orders_files_ValidationFileId",
                table: "work_orders");

            migrationBuilder.DropIndex(
                name: "IX_files_FolderId_WorkOrderId_NameKey",
                table: "files");

            migrationBuilder.RenameColumn(
                name: "ValidationFileId",
                table: "work_orders",
                newName: "ValidationFormId");

            migrationBuilder.RenameIndex(
                name: "IX_work_orders_ValidationFileId",
                table: "work_orders",
                newName: "IX_work_orders_ValidationFormId");

            migrationBuilder.RenameColumn(
                name: "CopiedFromFileId",
                table: "files",
                newName: "OwnerId");

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                table: "files",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "files");

            // Phase 4 pointed FAI orders at Explorer files; Phase 5 points them at the Forms library, so old picks are cleared (pick again from the library).
            migrationBuilder.Sql("UPDATE work_orders SET \"ValidationFormId\" = NULL;");
            // Work order files get their scope and owner; the old copied-from marker is retired.
            migrationBuilder.Sql("UPDATE files SET \"OwnerId\" = NULL;");
            migrationBuilder.Sql("UPDATE files SET \"Scope\" = 'wo', \"OwnerId\" = \"WorkOrderId\" WHERE \"WorkOrderId\" IS NOT NULL;");

            migrationBuilder.CreateTable(
                name: "form_templates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    TitleKey = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Category = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsRetired = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_form_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_form_templates_files_FileId",
                        column: x => x.FileId,
                        principalTable: "files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "filled_forms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TemplateVersion = table.Column<int>(type: "integer", nullable: false),
                    CopiedFromId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedByName = table.Column<string>(type: "text", nullable: true),
                    SignedOffAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SignedOffByName = table.Column<string>(type: "text", nullable: true),
                    SignOffNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_filled_forms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_filled_forms_files_FileId",
                        column: x => x.FileId,
                        principalTable: "files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_filled_forms_form_templates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "form_templates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_filled_forms_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "form_assignments",
                columns: table => new
                {
                    ProductLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AssignedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_form_assignments", x => new { x.ProductLineId, x.TemplateId });
                    table.ForeignKey(
                        name: "FK_form_assignments_form_templates_TemplateId",
                        column: x => x.TemplateId,
                        principalTable: "form_templates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_form_assignments_product_lines_ProductLineId",
                        column: x => x.ProductLineId,
                        principalTable: "product_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_files_FolderId",
                table: "files",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_files_Scope_FolderId_OwnerId_NameKey",
                table: "files",
                columns: new[] { "Scope", "FolderId", "OwnerId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_filled_forms_FileId",
                table: "filled_forms",
                column: "FileId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_filled_forms_TemplateId",
                table: "filled_forms",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_filled_forms_WorkOrderId",
                table: "filled_forms",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_form_assignments_TemplateId",
                table: "form_assignments",
                column: "TemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_form_templates_FileId",
                table: "form_templates",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_form_templates_TitleKey",
                table: "form_templates",
                column: "TitleKey",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_work_orders_form_templates_ValidationFormId",
                table: "work_orders",
                column: "ValidationFormId",
                principalTable: "form_templates",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_work_orders_form_templates_ValidationFormId",
                table: "work_orders");

            migrationBuilder.DropTable(
                name: "filled_forms");

            migrationBuilder.DropTable(
                name: "form_assignments");

            migrationBuilder.DropTable(
                name: "form_templates");

            migrationBuilder.DropIndex(
                name: "IX_files_FolderId",
                table: "files");

            migrationBuilder.DropIndex(
                name: "IX_files_Scope_FolderId_OwnerId_NameKey",
                table: "files");

            migrationBuilder.DropColumn(
                name: "Scope",
                table: "files");

            migrationBuilder.RenameColumn(
                name: "ValidationFormId",
                table: "work_orders",
                newName: "ValidationFileId");

            migrationBuilder.RenameIndex(
                name: "IX_work_orders_ValidationFormId",
                table: "work_orders",
                newName: "IX_work_orders_ValidationFileId");

            migrationBuilder.RenameColumn(
                name: "OwnerId",
                table: "files",
                newName: "CopiedFromFileId");

            migrationBuilder.CreateIndex(
                name: "IX_files_FolderId_WorkOrderId_NameKey",
                table: "files",
                columns: new[] { "FolderId", "WorkOrderId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_work_orders_files_ValidationFileId",
                table: "work_orders",
                column: "ValidationFileId",
                principalTable: "files",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
