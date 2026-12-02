using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FloorReturn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Findings",
                table: "work_orders",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Include8D",
                table: "work_orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "work_orders",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<Guid>(
                name: "ResumeWorkOrderId",
                table: "time_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "day_clock",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    InAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OutAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_day_clock", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "inspection_requests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartDescription = table.Column<string>(type: "text", nullable: true),
                    Quantity = table.Column<int>(type: "integer", nullable: true),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Requirement = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    WorkInstructionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Priority = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedByName = table.Column<string>(type: "text", nullable: false),
                    AssignedUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedUserName = table.Column<string>(type: "text", nullable: true),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Include8D = table.Column<bool>(type: "boolean", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkOrderNumber = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inspection_requests", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_day_clock_UserId_InAt",
                table: "day_clock",
                columns: new[] { "UserId", "InAt" });

            migrationBuilder.CreateIndex(
                name: "IX_inspection_requests_NumberKey",
                table: "inspection_requests",
                column: "NumberKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "day_clock");

            migrationBuilder.DropTable(
                name: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "Findings",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "Include8D",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "ResumeWorkOrderId",
                table: "time_entries");
        }
    }
}
