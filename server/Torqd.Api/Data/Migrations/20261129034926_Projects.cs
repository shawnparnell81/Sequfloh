using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class Projects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "work_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectId",
                table: "time_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Customer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedByName = table.Column<string>(type: "text", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledByName = table.Column<string>(type: "text", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByName = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "chargebacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    IncludeProjectTime = table.Column<bool>(type: "boolean", nullable: false),
                    PeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PeriodEnd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PeriodLabel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FilterTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    FilterLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Supplier = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SupplierReference = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    WorkOrderNumber = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PartDescription = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TaskDescription = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Result = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    QuantityInspected = table.Column<int>(type: "integer", nullable: true),
                    QuantityBad = table.Column<int>(type: "integer", nullable: true),
                    HourlyRate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    DiscoveryMethod = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SupplierPartNumber = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    LotCodes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RootCause = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    CorrectiveAction = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    Sections = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CrewHours = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    PeopleHours = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    TotalHours = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Personnel = table.Column<int>(type: "integer", nullable: false),
                    DateFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DateTo = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LaborCost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    PartsCost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    OtherCost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    TimeFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TotalledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledByName = table.Column<string>(type: "text", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByName = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chargebacks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chargebacks_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "crew_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PausedMinutes = table.Column<int>(type: "integer", nullable: false),
                    CrewSize = table.Column<int>(type: "integer", nullable: false),
                    Lead = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByName = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_crew_sessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_crew_sessions_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_crew_sessions_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_costs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_costs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_costs_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chargeback_costs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chargeback_costs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chargeback_costs_chargebacks_ReportId",
                        column: x => x.ReportId,
                        principalTable: "chargebacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chargeback_links",
                columns: table => new
                {
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Excluded = table.Column<bool>(type: "boolean", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chargeback_links", x => new { x.ReportId, x.WorkOrderId });
                    table.ForeignKey(
                        name: "FK_chargeback_links_chargebacks_ReportId",
                        column: x => x.ReportId,
                        principalTable: "chargebacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_chargeback_links_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "chargeback_parts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chargeback_parts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chargeback_parts_chargebacks_ReportId",
                        column: x => x.ReportId,
                        principalTable: "chargebacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_ProjectId",
                table: "work_orders",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_ProjectId",
                table: "time_entries",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_chargeback_costs_ReportId_Seq",
                table: "chargeback_costs",
                columns: new[] { "ReportId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_chargeback_links_WorkOrderId",
                table: "chargeback_links",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_chargeback_parts_ReportId_Seq",
                table: "chargeback_parts",
                columns: new[] { "ReportId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_chargebacks_ProjectId",
                table: "chargebacks",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_chargebacks_Seq",
                table: "chargebacks",
                column: "Seq",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_crew_sessions_ProjectId",
                table: "crew_sessions",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_crew_sessions_WorkOrderId",
                table: "crew_sessions",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_project_costs_ProjectId_Seq",
                table: "project_costs",
                columns: new[] { "ProjectId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_projects_NameKey",
                table: "projects",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_projects_Status",
                table: "projects",
                column: "Status");

            migrationBuilder.AddForeignKey(
                name: "FK_time_entries_projects_ProjectId",
                table: "time_entries",
                column: "ProjectId",
                principalTable: "projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_work_orders_projects_ProjectId",
                table: "work_orders",
                column: "ProjectId",
                principalTable: "projects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_time_entries_projects_ProjectId",
                table: "time_entries");

            migrationBuilder.DropForeignKey(
                name: "FK_work_orders_projects_ProjectId",
                table: "work_orders");

            migrationBuilder.DropTable(
                name: "chargeback_costs");

            migrationBuilder.DropTable(
                name: "chargeback_links");

            migrationBuilder.DropTable(
                name: "chargeback_parts");

            migrationBuilder.DropTable(
                name: "crew_sessions");

            migrationBuilder.DropTable(
                name: "project_costs");

            migrationBuilder.DropTable(
                name: "chargebacks");

            migrationBuilder.DropTable(
                name: "projects");

            migrationBuilder.DropIndex(
                name: "IX_work_orders_ProjectId",
                table: "work_orders");

            migrationBuilder.DropIndex(
                name: "IX_time_entries_ProjectId",
                table: "time_entries");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "ProjectId",
                table: "time_entries");
        }
    }
}
