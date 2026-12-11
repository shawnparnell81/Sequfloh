using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProductPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "apqp_projects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LeadName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TargetLaunch = table.Column<DateOnly>(type: "date", nullable: true),
                    Scope = table.Column<string>(type: "text", nullable: true),
                    Phase = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    GateNotes = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_apqp_projects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_apqp_projects_customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_apqp_projects_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "pfmeas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Revision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Team = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NextReview = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleasedByName = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pfmeas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pfmeas_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ppap_submissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartRevision = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ApqpProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ElementsDone = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SubmittedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DecisionOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CustomerComments = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ppap_submissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ppap_submissions_apqp_projects_ApqpProjectId",
                        column: x => x.ApqpProjectId,
                        principalTable: "apqp_projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ppap_submissions_customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ppap_submissions_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "control_plans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PfmeaId = table.Column<Guid>(type: "uuid", nullable: true),
                    Phase = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Revision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    KeyContact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ProcessFlowReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleasedByName = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_control_plans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_control_plans_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_control_plans_pfmeas_PfmeaId",
                        column: x => x.PfmeaId,
                        principalTable: "pfmeas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "pfmea_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PfmeaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    ProcessStep = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Function = table.Column<string>(type: "text", nullable: true),
                    FailureMode = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Effect = table.Column<string>(type: "text", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: false),
                    Classification = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Cause = table.Column<string>(type: "text", nullable: false),
                    PreventionControls = table.Column<string>(type: "text", nullable: true),
                    Occurrence = table.Column<int>(type: "integer", nullable: false),
                    DetectionControls = table.Column<string>(type: "text", nullable: true),
                    Detection = table.Column<int>(type: "integer", nullable: false),
                    Rpn = table.Column<int>(type: "integer", nullable: false),
                    ActionPriority = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    RecommendedAction = table.Column<string>(type: "text", nullable: true),
                    Responsible = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TargetDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ActionTaken = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pfmea_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_pfmea_lines_pfmeas_PfmeaId",
                        column: x => x.PfmeaId,
                        principalTable: "pfmeas",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "control_plan_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ControlPlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    OperationNo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProcessStep = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    MachineTooling = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Characteristic = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CharacteristicType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SpecialCharacteristic = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Specification = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Lsl = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    Usl = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    MeasurementMethod = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    SampleSize = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Frequency = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ControlMethod = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ReactionPlan = table.Column<string>(type: "text", nullable: false),
                    Responsible = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PfmeaLineId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_control_plan_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_control_plan_lines_control_plans_ControlPlanId",
                        column: x => x.ControlPlanId,
                        principalTable: "control_plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_control_plan_lines_pfmea_lines_PfmeaLineId",
                        column: x => x.PfmeaLineId,
                        principalTable: "pfmea_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_apqp_projects_CustomerId",
                table: "apqp_projects",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_apqp_projects_NumberKey",
                table: "apqp_projects",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_apqp_projects_PartId",
                table: "apqp_projects",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_control_plan_lines_ControlPlanId",
                table: "control_plan_lines",
                column: "ControlPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_control_plan_lines_PfmeaLineId",
                table: "control_plan_lines",
                column: "PfmeaLineId");

            migrationBuilder.CreateIndex(
                name: "IX_control_plans_NumberKey",
                table: "control_plans",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_control_plans_PartId",
                table: "control_plans",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_control_plans_PfmeaId",
                table: "control_plans",
                column: "PfmeaId");

            migrationBuilder.CreateIndex(
                name: "IX_pfmea_lines_PfmeaId",
                table: "pfmea_lines",
                column: "PfmeaId");

            migrationBuilder.CreateIndex(
                name: "IX_pfmeas_NumberKey",
                table: "pfmeas",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pfmeas_PartId",
                table: "pfmeas",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_ppap_submissions_ApqpProjectId",
                table: "ppap_submissions",
                column: "ApqpProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ppap_submissions_CustomerId",
                table: "ppap_submissions",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ppap_submissions_NumberKey",
                table: "ppap_submissions",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ppap_submissions_PartId",
                table: "ppap_submissions",
                column: "PartId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "control_plan_lines");

            migrationBuilder.DropTable(
                name: "ppap_submissions");

            migrationBuilder.DropTable(
                name: "control_plans");

            migrationBuilder.DropTable(
                name: "pfmea_lines");

            migrationBuilder.DropTable(
                name: "apqp_projects");

            migrationBuilder.DropTable(
                name: "pfmeas");
        }
    }
}
