using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScriptRuns_OrganizationID",
                table: "ScriptRuns");

            migrationBuilder.DropIndex(
                name: "IX_ScriptResults_DeviceID",
                table: "ScriptResults");

            migrationBuilder.DropIndex(
                name: "IX_DevicePatches_DeviceID",
                table: "DevicePatches");

            migrationBuilder.CreateIndex(
                name: "IX_SharedFiles_Timestamp",
                table: "SharedFiles",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_ScriptRuns_OrganizationID_RunAt",
                table: "ScriptRuns",
                columns: new[] { "OrganizationID", "RunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ScriptResults_DeviceID_TimeStamp",
                table: "ScriptResults",
                columns: new[] { "DeviceID", "TimeStamp" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_OrganizationID",
                table: "Devices",
                column: "OrganizationID");

            migrationBuilder.CreateIndex(
                name: "IX_DevicePatches_DeviceID_PatchId",
                table: "DevicePatches",
                columns: new[] { "DeviceID", "PatchId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SharedFiles_Timestamp",
                table: "SharedFiles");

            migrationBuilder.DropIndex(
                name: "IX_ScriptRuns_OrganizationID_RunAt",
                table: "ScriptRuns");

            migrationBuilder.DropIndex(
                name: "IX_ScriptResults_DeviceID_TimeStamp",
                table: "ScriptResults");

            migrationBuilder.DropIndex(
                name: "IX_Devices_OrganizationID",
                table: "Devices");

            migrationBuilder.DropIndex(
                name: "IX_DevicePatches_DeviceID_PatchId",
                table: "DevicePatches");

            migrationBuilder.CreateIndex(
                name: "IX_ScriptRuns_OrganizationID",
                table: "ScriptRuns",
                column: "OrganizationID");

            migrationBuilder.CreateIndex(
                name: "IX_ScriptResults_DeviceID",
                table: "ScriptResults",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_DevicePatches_DeviceID",
                table: "DevicePatches",
                column: "DeviceID");
        }
    }
}
