using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderChatAndChannels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProductLineId",
                table: "conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkOrderId",
                table: "conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_conversations_ProductLineId",
                table: "conversations",
                column: "ProductLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_conversations_WorkOrderId",
                table: "conversations",
                column: "WorkOrderId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_conversations_product_lines_ProductLineId",
                table: "conversations",
                column: "ProductLineId",
                principalTable: "product_lines",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_conversations_work_orders_WorkOrderId",
                table: "conversations",
                column: "WorkOrderId",
                principalTable: "work_orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_conversations_product_lines_ProductLineId",
                table: "conversations");

            migrationBuilder.DropForeignKey(
                name: "FK_conversations_work_orders_WorkOrderId",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "IX_conversations_ProductLineId",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "IX_conversations_WorkOrderId",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "ProductLineId",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "WorkOrderId",
                table: "conversations");
        }
    }
}
