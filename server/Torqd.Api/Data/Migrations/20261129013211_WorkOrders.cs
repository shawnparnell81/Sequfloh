using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_files_FolderId_NameKey",
                table: "files");

            migrationBuilder.AddColumn<Guid>(
                name: "CopiedFromFileId",
                table: "files",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "files",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "work_order_types",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NameKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Prefix = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    PrefixKey = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Color = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    NextNumber = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_types", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "work_orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    NumberKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Customer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Quantity = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PartDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProductLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    DrawingId = table.Column<Guid>(type: "uuid", nullable: true),
                    DrawingRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    DrawingNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DrawingRevision = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ValidationFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkInstructionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SignOffRequired = table.Column<bool>(type: "boolean", nullable: false),
                    SignedOffAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SignedOffById = table.Column<Guid>(type: "uuid", nullable: true),
                    SignedOffByName = table.Column<string>(type: "text", nullable: true),
                    SignOffNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    HoldReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedByName = table.Column<string>(type: "text", nullable: true),
                    CloseNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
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
                    table.PrimaryKey("PK_work_orders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_orders_drawing_revisions_DrawingRevisionId",
                        column: x => x.DrawingRevisionId,
                        principalTable: "drawing_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_drawings_DrawingId",
                        column: x => x.DrawingId,
                        principalTable: "drawings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_files_ValidationFileId",
                        column: x => x.ValidationFileId,
                        principalTable: "files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_parts_PartId",
                        column: x => x.PartId,
                        principalTable: "parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_product_lines_ProductLineId",
                        column: x => x.ProductLineId,
                        principalTable: "product_lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_work_instructions_WorkInstructionId",
                        column: x => x.WorkInstructionId,
                        principalTable: "work_instructions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_orders_work_order_types_TypeId",
                        column: x => x.TypeId,
                        principalTable: "work_order_types",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "time_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Activity = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_entries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_time_entries_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_order_crew",
                columns: table => new
                {
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    How = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_crew", x => new { x.WorkOrderId, x.UserId });
                    table.ForeignKey(
                        name: "FK_work_order_crew_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "work_order_parts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    PartNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_parts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_work_order_parts_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "time_corrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TimeEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OldStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OldEndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedByName = table.Column<string>(type: "text", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_corrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_time_corrections_time_entries_TimeEntryId",
                        column: x => x.TimeEntryId,
                        principalTable: "time_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_files_FolderId_WorkOrderId_NameKey",
                table: "files",
                columns: new[] { "FolderId", "WorkOrderId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_files_WorkOrderId",
                table: "files",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_time_corrections_Status",
                table: "time_corrections",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_time_corrections_TimeEntryId",
                table: "time_corrections",
                column: "TimeEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_running",
                table: "time_entries",
                column: "UserId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_UserId_StartedAt",
                table: "time_entries",
                columns: new[] { "UserId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_time_entries_WorkOrderId",
                table: "time_entries",
                column: "WorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_parts_WorkOrderId_Seq",
                table: "work_order_parts",
                columns: new[] { "WorkOrderId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_work_order_types_NameKey",
                table: "work_order_types",
                column: "NameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_order_types_PrefixKey",
                table: "work_order_types",
                column: "PrefixKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_CreatedAt",
                table: "work_orders",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_DrawingId",
                table: "work_orders",
                column: "DrawingId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_DrawingRevisionId",
                table: "work_orders",
                column: "DrawingRevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_NumberKey",
                table: "work_orders",
                column: "NumberKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_PartId",
                table: "work_orders",
                column: "PartId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_ProductLineId",
                table: "work_orders",
                column: "ProductLineId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_Status",
                table: "work_orders",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_TypeId",
                table: "work_orders",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_ValidationFileId",
                table: "work_orders",
                column: "ValidationFileId");

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_WorkInstructionId",
                table: "work_orders",
                column: "WorkInstructionId");

            migrationBuilder.AddForeignKey(
                name: "FK_files_work_orders_WorkOrderId",
                table: "files",
                column: "WorkOrderId",
                principalTable: "work_orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_files_work_orders_WorkOrderId",
                table: "files");

            migrationBuilder.DropTable(
                name: "time_corrections");

            migrationBuilder.DropTable(
                name: "work_order_crew");

            migrationBuilder.DropTable(
                name: "work_order_parts");

            migrationBuilder.DropTable(
                name: "time_entries");

            migrationBuilder.DropTable(
                name: "work_orders");

            migrationBuilder.DropTable(
                name: "work_order_types");

            migrationBuilder.DropIndex(
                name: "IX_files_FolderId_WorkOrderId_NameKey",
                table: "files");

            migrationBuilder.DropIndex(
                name: "IX_files_WorkOrderId",
                table: "files");

            migrationBuilder.DropColumn(
                name: "CopiedFromFileId",
                table: "files");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "files");

            migrationBuilder.CreateIndex(
                name: "IX_files_FolderId_NameKey",
                table: "files",
                columns: new[] { "FolderId", "NameKey" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }
    }
}
