using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModuleBuild : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "users",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AcceptNumber",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CriticalDefects",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DefectsFound",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InspectionResult",
                table: "inspection_requests",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InspectionType",
                table: "inspection_requests",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Lot",
                table: "inspection_requests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LotSize",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MajorDefects",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MinorDefects",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RejectNumber",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SampleSize",
                table: "inspection_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "development_packets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PartKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProductLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ReleaseChoice = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleasedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReleasedByName = table.Column<string>(type: "text", nullable: true),
                    ReleasedPartId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_development_packets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_development_packets_product_lines_ProductLineId",
                        column: x => x.ProductLineId,
                        principalTable: "product_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "inspection_report_lines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InspectionRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    Parameter = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Specification = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Actual = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Result = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inspection_report_lines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inspection_report_lines_inspection_requests_InspectionReque~",
                        column: x => x.InspectionRequestId,
                        principalTable: "inspection_requests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ncr_records",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartDescription = table.Column<string>(type: "text", nullable: true),
                    DrawingId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuantityAffected = table.Column<int>(type: "integer", nullable: true),
                    Found = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    FoundByName = table.Column<string>(type: "text", nullable: true),
                    Repairable = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Disposition = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DispositionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedByName = table.Column<string>(type: "text", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkOrderNumber = table.Column<string>(type: "text", nullable: true),
                    InspectionRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ncr_records", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ncr_records_drawings_DrawingId",
                        column: x => x.DrawingId,
                        principalTable: "drawings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ncr_records_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "repair_profiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkInstructionId = table.Column<Guid>(type: "uuid", nullable: true),
                    DrawingId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repair_profiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_repair_profiles_drawings_DrawingId",
                        column: x => x.DrawingId,
                        principalTable: "drawings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_repair_profiles_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_repair_profiles_work_instructions_WorkInstructionId",
                        column: x => x.WorkInstructionId,
                        principalTable: "work_instructions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "sites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsMain = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "development_drawings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacketId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    DrawingNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Revision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_development_drawings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_development_drawings_development_packets_PacketId",
                        column: x => x.PacketId,
                        principalTable: "development_packets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "development_links",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_development_links", x => x.Id);
                    table.ForeignKey(
                        name: "FK_development_links_development_packets_PacketId",
                        column: x => x.PacketId,
                        principalTable: "development_packets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "development_notes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PacketId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_development_notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_development_notes_development_packets_PacketId",
                        column: x => x.PacketId,
                        principalTable: "development_packets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "repair_profile_parts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repair_profile_parts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_repair_profile_parts_repair_profiles_ProfileId",
                        column: x => x.ProfileId,
                        principalTable: "repair_profiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_SiteId",
                table: "users",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_development_drawings_PacketId",
                table: "development_drawings",
                column: "PacketId");

            migrationBuilder.CreateIndex(
                name: "IX_development_links_PacketId_Kind_TargetId",
                table: "development_links",
                columns: new[] { "PacketId", "Kind", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_development_notes_PacketId",
                table: "development_notes",
                column: "PacketId");

            migrationBuilder.CreateIndex(
                name: "IX_development_packets_PartKey",
                table: "development_packets",
                column: "PartKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_development_packets_ProductLineId",
                table: "development_packets",
                column: "ProductLineId");

            migrationBuilder.CreateIndex(
                name: "IX_inspection_report_lines_InspectionRequestId_Seq",
                table: "inspection_report_lines",
                columns: new[] { "InspectionRequestId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_ncr_records_DrawingId",
                table: "ncr_records",
                column: "DrawingId");

            migrationBuilder.CreateIndex(
                name: "IX_ncr_records_NumberKey",
                table: "ncr_records",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ncr_records_PartId",
                table: "ncr_records",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_repair_profile_parts_ProfileId",
                table: "repair_profile_parts",
                column: "ProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_repair_profiles_DrawingId",
                table: "repair_profiles",
                column: "DrawingId");

            migrationBuilder.CreateIndex(
                name: "IX_repair_profiles_PartId",
                table: "repair_profiles",
                column: "PartId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_repair_profiles_WorkInstructionId",
                table: "repair_profiles",
                column: "WorkInstructionId");

            migrationBuilder.CreateIndex(
                name: "IX_sites_NameKey",
                table: "sites",
                column: "NameKey",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_users_sites_SiteId",
                table: "users",
                column: "SiteId",
                principalTable: "sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_users_sites_SiteId",
                table: "users");

            migrationBuilder.DropTable(
                name: "development_drawings");

            migrationBuilder.DropTable(
                name: "development_links");

            migrationBuilder.DropTable(
                name: "development_notes");

            migrationBuilder.DropTable(
                name: "inspection_report_lines");

            migrationBuilder.DropTable(
                name: "ncr_records");

            migrationBuilder.DropTable(
                name: "repair_profile_parts");

            migrationBuilder.DropTable(
                name: "sites");

            migrationBuilder.DropTable(
                name: "development_packets");

            migrationBuilder.DropTable(
                name: "repair_profiles");

            migrationBuilder.DropIndex(
                name: "IX_users_SiteId",
                table: "users");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "users");

            migrationBuilder.DropColumn(
                name: "AcceptNumber",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "CriticalDefects",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "DefectsFound",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "InspectionResult",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "InspectionType",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "Lot",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "LotSize",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "MajorDefects",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "MinorDefects",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "RejectNumber",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "SampleSize",
                table: "inspection_requests");
        }
    }
}
