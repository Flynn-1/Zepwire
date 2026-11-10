using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddProductionIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Devices_OrganizationID",
                table: "Devices");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_DeviceID",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_OrganizationID",
                table: "Alerts");



            migrationBuilder.CreateIndex(
                name: "IX_Devices_OrganizationID_IsOnline_LastOnline",
                table: "Devices",
                columns: new[] { "OrganizationID", "IsOnline", "LastOnline" });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_DeviceID_CreatedOn",
                table: "Alerts",
                columns: new[] { "DeviceID", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_OrganizationID_CreatedOn",
                table: "Alerts",
                columns: new[] { "OrganizationID", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Activities_OrganizationID_CreatedAt",
                table: "Activities",
                columns: new[] { "OrganizationID", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Devices_OrganizationID_IsOnline_LastOnline",
                table: "Devices");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_DeviceID_CreatedOn",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_OrganizationID_CreatedOn",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Activities_OrganizationID_CreatedAt",
                table: "Activities");



            migrationBuilder.CreateIndex(
                name: "IX_Devices_OrganizationID",
                table: "Devices",
                column: "OrganizationID");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_DeviceID",
                table: "Alerts",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_OrganizationID",
                table: "Alerts",
                column: "OrganizationID");
        }
    }
}
