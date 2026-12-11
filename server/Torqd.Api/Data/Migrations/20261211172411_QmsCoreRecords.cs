using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class QmsCoreRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "complaint_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CustomerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CustomerReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SafetyRelated = table.Column<bool>(type: "boolean", nullable: false),
                    RegulatoryReportable = table.Column<bool>(type: "boolean", nullable: false),
                    RegulatoryNotes = table.Column<string>(type: "text", nullable: true),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LotOrDateCode = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    QuantityAffected = table.Column<int>(type: "integer", nullable: true),
                    ClaimAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    VehicleInfo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Containment = table.Column<string>(type: "text", nullable: true),
                    RootCause = table.Column<string>(type: "text", nullable: true),
                    Response = table.Column<string>(type: "text", nullable: true),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ResponseDue = table.Column<DateOnly>(type: "date", nullable: true),
                    RespondedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    NcrId = table.Column<Guid>(type: "uuid", nullable: true),
                    CapaId = table.Column<Guid>(type: "uuid", nullable: true),
                    ErpReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_complaint_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_complaint_records_customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_complaint_records_ncr_records_NcrId",
                        column: x => x.NcrId,
                        principalTable: "ncr_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_complaint_records_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "mrb_dispositions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NcrId = table.Column<Guid>(type: "uuid", nullable: false),
                    Disposition = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Justification = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CustomerApprovalRequired = table.Column<bool>(type: "boolean", nullable: false),
                    CustomerApprovalReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Members = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ErpReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mrb_dispositions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_mrb_dispositions_ncr_records_NcrId",
                        column: x => x.NcrId,
                        principalTable: "ncr_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CodeKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Commodity = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SupplierType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Certification = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CertificateExpires = table.Column<DateOnly>(type: "date", nullable: true),
                    Risk = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ContactName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ContactEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Phone = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    QualityRequirements = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StatusReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ErpId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ErpSyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suppliers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "capa_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Severity = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NcrId = table.Column<Guid>(type: "uuid", nullable: true),
                    ComplaintId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    Team = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Problem = table.Column<string>(type: "text", nullable: true),
                    Containment = table.Column<string>(type: "text", nullable: true),
                    RootCauseMethod = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RootCause = table.Column<string>(type: "text", nullable: true),
                    EscapePoint = table.Column<string>(type: "text", nullable: true),
                    Verification = table.Column<string>(type: "text", nullable: true),
                    Prevention = table.Column<string>(type: "text", nullable: true),
                    Closure = table.Column<string>(type: "text", nullable: true),
                    OwnerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedByName = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_capa_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_capa_records_complaint_records_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "complaint_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_capa_records_ncr_records_NcrId",
                        column: x => x.NcrId,
                        principalTable: "ncr_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_capa_records_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_capa_records_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "scar_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Problem = table.Column<string>(type: "text", nullable: false),
                    NcrId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    QuantityAffected = table.Column<int>(type: "integer", nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ResponseDue = table.Column<DateOnly>(type: "date", nullable: true),
                    Containment = table.Column<string>(type: "text", nullable: true),
                    RootCause = table.Column<string>(type: "text", nullable: true),
                    CorrectiveAction = table.Column<string>(type: "text", nullable: true),
                    Verification = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scar_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_scar_records_ncr_records_NcrId",
                        column: x => x.NcrId,
                        principalTable: "ncr_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_scar_records_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_scar_records_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_scorecards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    QualityPpm = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    OnTimePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Responsiveness = table.Column<int>(type: "integer", nullable: false),
                    ScarCount = table.Column<int>(type: "integer", nullable: false),
                    Score = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    Rating = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Comments = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_scorecards", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplier_scorecards_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "capa_actions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CapaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    OwnerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VerifiedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_capa_actions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_capa_actions_capa_records_CapaId",
                        column: x => x.CapaId,
                        principalTable: "capa_records",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_capa_actions_CapaId",
                table: "capa_actions",
                column: "CapaId");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_ComplaintId",
                table: "capa_records",
                column: "ComplaintId");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_NcrId",
                table: "capa_records",
                column: "NcrId");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_NumberKey",
                table: "capa_records",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_PartId",
                table: "capa_records",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_Status",
                table: "capa_records",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_SupplierId",
                table: "capa_records",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_CustomerId",
                table: "complaint_records",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_ErpReference",
                table: "complaint_records",
                column: "ErpReference");

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_NcrId",
                table: "complaint_records",
                column: "NcrId");

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_NumberKey",
                table: "complaint_records",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_PartId",
                table: "complaint_records",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_complaint_records_Status",
                table: "complaint_records",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_mrb_dispositions_NcrId",
                table: "mrb_dispositions",
                column: "NcrId");

            migrationBuilder.CreateIndex(
                name: "IX_scar_records_NcrId",
                table: "scar_records",
                column: "NcrId");

            migrationBuilder.CreateIndex(
                name: "IX_scar_records_NumberKey",
                table: "scar_records",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scar_records_PartId",
                table: "scar_records",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_scar_records_SupplierId",
                table: "scar_records",
                column: "SupplierId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_scorecards_SupplierId_Period",
                table: "supplier_scorecards",
                columns: new[] { "SupplierId", "Period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_CodeKey",
                table: "suppliers",
                column: "CodeKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_ErpId",
                table: "suppliers",
                column: "ErpId",
                unique: true,
                filter: "\"ErpId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "capa_actions");

            migrationBuilder.DropTable(
                name: "mrb_dispositions");

            migrationBuilder.DropTable(
                name: "scar_records");

            migrationBuilder.DropTable(
                name: "supplier_scorecards");

            migrationBuilder.DropTable(
                name: "capa_records");

            migrationBuilder.DropTable(
                name: "complaint_records");

            migrationBuilder.DropTable(
                name: "suppliers");
        }
    }
}
