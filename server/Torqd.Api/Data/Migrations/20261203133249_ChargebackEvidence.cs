using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChargebackEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DateDiscovered",
                table: "work_orders",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiscoveredBy",
                table: "work_orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PurchaseOrder",
                table: "work_orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QtyAffected",
                table: "work_orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecallNumber",
                table: "work_orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RepairMethod",
                table: "work_orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TestColumns",
                table: "work_orders",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WarrantyClaim",
                table: "work_orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "work_order_test_files",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Batch = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TestDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Tested = table.Column<int>(type: "integer", nullable: true),
                    Passed = table.Column<int>(type: "integer", nullable: true),
                    Failed = table.Column<int>(type: "integer", nullable: true),
                    KeyValues = table.Column<string>(type: "text", nullable: false),
                    UploadedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_test_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_order_test_files_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_order_test_files_FileId",
                table: "work_order_test_files",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_test_files_WorkOrderId",
                table: "work_order_test_files",
                column: "WorkOrderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_order_test_files");

            migrationBuilder.DropColumn(
                name: "DateDiscovered",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "DiscoveredBy",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "PurchaseOrder",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "QtyAffected",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "RecallNumber",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "RepairMethod",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "TestColumns",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "WarrantyClaim",
                table: "work_orders");
        }
    }
}
