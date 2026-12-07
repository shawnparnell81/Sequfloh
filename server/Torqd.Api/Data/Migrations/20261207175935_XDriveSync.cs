using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class XDriveSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "xdrive_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Target = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Path = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    PathKey = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    LastSize = table.Column<long>(type: "bigint", nullable: false),
                    LastModified = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AppSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AppSize = table.Column<long>(type: "bigint", nullable: false),
                    SyncedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastOutcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LastMessage = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xdrive_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "xdrive_runs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Computer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Scanned = table.Column<int>(type: "integer", nullable: false),
                    Added = table.Column<int>(type: "integer", nullable: false),
                    Updated = table.Column<int>(type: "integer", nullable: false),
                    Unchanged = table.Column<int>(type: "integer", nullable: false),
                    Skipped = table.Column<int>(type: "integer", nullable: false),
                    Errors = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_xdrive_runs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_xdrive_items_LastOutcome",
                table: "xdrive_items",
                column: "LastOutcome");

            migrationBuilder.CreateIndex(
                name: "IX_xdrive_items_Target_PathKey",
                table: "xdrive_items",
                columns: new[] { "Target", "PathKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_xdrive_runs_StartedAt",
                table: "xdrive_runs",
                column: "StartedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "xdrive_items");

            migrationBuilder.DropTable(
                name: "xdrive_runs");
        }
    }
}
