using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Torqd.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NetSuiteConnection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "netsuite_profiles",
                columns: table => new
                {
                    Profile = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    AccountId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AuthMethod = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ScopeRestWebServices = table.Column<bool>(type: "boolean", nullable: false),
                    ScopeRestlets = table.Column<bool>(type: "boolean", nullable: false),
                    RestletScriptId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RestletDeployId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CertificatePem = table.Column<string>(type: "text", nullable: false),
                    CertificateNotAfter = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Secrets = table.Column<string>(type: "text", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_netsuite_profiles", x => x.Profile);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "netsuite_profiles");
        }
    }
}
