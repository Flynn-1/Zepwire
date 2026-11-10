using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddPhase2And3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DevicePatches",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedOn = table.Column<string>(type: "TEXT", nullable: false),
                    DeviceID = table.Column<string>(type: "TEXT", nullable: false),
                    PatchId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    Severity = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    IsInstalled = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevicePatches", x => x.ID);
                    table.ForeignKey(
                        name: "FK_DevicePatches_Devices_DeviceID",
                        column: x => x.DeviceID,
                        principalTable: "Devices",
                        principalColumn: "ID");
                });

            migrationBuilder.CreateTable(
                name: "RemediationPolicies",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedOn = table.Column<string>(type: "TEXT", nullable: false),
                    AlertType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SavedScriptId = table.Column<string>(type: "TEXT", nullable: false),
                    SavedScriptId1 = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    OrganizationID = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemediationPolicies", x => x.ID);
                    table.ForeignKey(
                        name: "FK_RemediationPolicies_Organizations_OrganizationID",
                        column: x => x.OrganizationID,
                        principalTable: "Organizations",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RemediationPolicies_SavedScripts_SavedScriptId1",
                        column: x => x.SavedScriptId1,
                        principalTable: "SavedScripts",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DevicePatches_DeviceID",
                table: "DevicePatches",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_RemediationPolicies_OrganizationID",
                table: "RemediationPolicies",
                column: "OrganizationID");

            migrationBuilder.CreateIndex(
                name: "IX_RemediationPolicies_SavedScriptId1",
                table: "RemediationPolicies",
                column: "SavedScriptId1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DevicePatches");

            migrationBuilder.DropTable(
                name: "RemediationPolicies");
        }
    }
}
