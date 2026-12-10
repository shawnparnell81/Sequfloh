using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderSite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "work_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SiteId",
                table: "inspection_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_orders_SiteId",
                table: "work_orders",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_inspection_requests_SiteId",
                table: "inspection_requests",
                column: "SiteId");

            migrationBuilder.AddForeignKey(
                name: "FK_inspection_requests_sites_SiteId",
                table: "inspection_requests",
                column: "SiteId",
                principalTable: "sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_work_orders_sites_SiteId",
                table: "work_orders",
                column: "SiteId",
                principalTable: "sites",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_inspection_requests_sites_SiteId",
                table: "inspection_requests");

            migrationBuilder.DropForeignKey(
                name: "FK_work_orders_sites_SiteId",
                table: "work_orders");

            migrationBuilder.DropIndex(
                name: "IX_work_orders_SiteId",
                table: "work_orders");

            migrationBuilder.DropIndex(
                name: "IX_inspection_requests_SiteId",
                table: "inspection_requests");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "SiteId",
                table: "inspection_requests");
        }
    }
}
