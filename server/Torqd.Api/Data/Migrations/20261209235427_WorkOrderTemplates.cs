using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_order_templates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Customer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Quantity = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    Priority = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SignOffRequired = table.Column<bool>(type: "boolean", nullable: false),
                    Include8D = table.Column<bool>(type: "boolean", nullable: false),
                    WorkInstructionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValidationFormId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartsJson = table.Column<string>(type: "text", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_templates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_order_templates_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_order_templates_work_instructions_WorkInstructionId",
                        column: x => x.WorkInstructionId,
                        principalTable: "work_instructions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_order_templates_work_order_types_TypeId",
                        column: x => x.TypeId,
                        principalTable: "work_order_types",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_order_templates_NameKey",
                table: "work_order_templates",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_order_templates_PartId",
                table: "work_order_templates",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_templates_TypeId",
                table: "work_order_templates",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_templates_WorkInstructionId",
                table: "work_order_templates",
                column: "WorkInstructionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_order_templates");
        }
    }
}
