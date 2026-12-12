using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NcrSourceAndCapaCustomer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "FoundOn",
                table: "ncr_records",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "ncr_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceType",
                table: "ncr_records",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceWorkOrderId",
                table: "ncr_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerId",
                table: "capa_records",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ncr_records_SourceType_SourceId",
                table: "ncr_records",
                columns: new[] { "SourceType", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_ncr_records_SourceWorkOrderId",
                table: "ncr_records",
                column: "SourceWorkOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_capa_records_CustomerId",
                table: "capa_records",
                column: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_capa_records_customers_CustomerId",
                table: "capa_records",
                column: "CustomerId",
                principalTable: "customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ncr_records_work_orders_SourceWorkOrderId",
                table: "ncr_records",
                column: "SourceWorkOrderId",
                principalTable: "work_orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_capa_records_customers_CustomerId",
                table: "capa_records");

            migrationBuilder.DropForeignKey(
                name: "FK_ncr_records_work_orders_SourceWorkOrderId",
                table: "ncr_records");

            migrationBuilder.DropIndex(
                name: "IX_ncr_records_SourceType_SourceId",
                table: "ncr_records");

            migrationBuilder.DropIndex(
                name: "IX_ncr_records_SourceWorkOrderId",
                table: "ncr_records");

            migrationBuilder.DropIndex(
                name: "IX_capa_records_CustomerId",
                table: "capa_records");

            migrationBuilder.DropColumn(
                name: "FoundOn",
                table: "ncr_records");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "ncr_records");

            migrationBuilder.DropColumn(
                name: "SourceType",
                table: "ncr_records");

            migrationBuilder.DropColumn(
                name: "SourceWorkOrderId",
                table: "ncr_records");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "capa_records");
        }
    }
}
