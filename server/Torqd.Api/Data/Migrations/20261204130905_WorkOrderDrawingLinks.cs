using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderDrawingLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "work_order_drawing_links",
                columns: table => new
                {
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    DrawingId = table.Column<Guid>(type: "uuid", nullable: false),
                    DrawingRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    LinkedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LinkedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_order_drawing_links", x => new { x.WorkOrderId, x.DrawingId });
                    table.ForeignKey(
                        name: "FK_work_order_drawing_links_drawing_revisions_DrawingRevisionId",
                        column: x => x.DrawingRevisionId,
                        principalTable: "drawing_revisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_work_order_drawing_links_drawings_DrawingId",
                        column: x => x.DrawingId,
                        principalTable: "drawings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_work_order_drawing_links_work_orders_WorkOrderId",
                        column: x => x.WorkOrderId,
                        principalTable: "work_orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_work_order_drawing_links_DrawingId",
                table: "work_order_drawing_links",
                column: "DrawingId");

            migrationBuilder.CreateIndex(
                name: "IX_work_order_drawing_links_DrawingRevisionId",
                table: "work_order_drawing_links",
                column: "DrawingRevisionId");

            // Existing FAI orders already stored a drawing on the work order row. Copy those into the new table; drawings themselves are not changed.
            migrationBuilder.Sql(@"
INSERT INTO work_order_drawing_links (""WorkOrderId"", ""DrawingId"", ""DrawingRevisionId"", ""LinkedAt"", ""LinkedByName"", ""Method"")
SELECT w.""Id"", w.""DrawingId"",
       CASE WHEN w.""DrawingRevisionId"" IS NOT NULL AND EXISTS (SELECT 1 FROM drawing_revisions r WHERE r.""Id"" = w.""DrawingRevisionId"") THEN w.""DrawingRevisionId"" ELSE NULL END,
       w.""CreatedAt"", w.""CreatedByName"", 'carried'
FROM work_orders w
WHERE w.""DrawingId"" IS NOT NULL
  AND EXISTS (SELECT 1 FROM drawings d WHERE d.""Id"" = w.""DrawingId"")
ON CONFLICT DO NOTHING;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "work_order_drawing_links");
        }
    }
}
