using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class FaiCloseResult : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FaiConcessionReason",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FaiDecidedAt",
                table: "work_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FaiDecidedById",
                table: "work_orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiDecidedByName",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiDecisionNote",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiDisposition",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiResult",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FaiResultAt",
                table: "work_orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiResultByName",
                table: "work_orders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaiResultNote",
                table: "work_orders",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FaiConcessionReason",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiDecidedAt",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiDecidedById",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiDecidedByName",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiDecisionNote",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiDisposition",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiResult",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiResultAt",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiResultByName",
                table: "work_orders");

            migrationBuilder.DropColumn(
                name: "FaiResultNote",
                table: "work_orders");
        }
    }
}
