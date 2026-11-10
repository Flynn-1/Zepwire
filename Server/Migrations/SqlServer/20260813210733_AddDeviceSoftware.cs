using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddDeviceSoftware : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SharedFiles_OrganizationID",
                table: "SharedFiles");

            migrationBuilder.CreateTable(
                name: "DeviceSoftware",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    LastSynced = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeviceID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Version = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Publisher = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    InstallDate = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UninstallString = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Architecture = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceSoftware", x => x.ID);
                    table.ForeignKey(
                        name: "FK_DeviceSoftware_Devices_DeviceID",
                        column: x => x.DeviceID,
                        principalTable: "Devices",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebhookDeliveries",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    OrganizationID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    WebhookEndpointID = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    IsDelivered = table.Column<bool>(type: "bit", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookDeliveries", x => x.ID);
                    table.ForeignKey(
                        name: "FK_WebhookDeliveries_Organizations_OrganizationID",
                        column: x => x.OrganizationID,
                        principalTable: "Organizations",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedFiles_OrganizationID_Timestamp",
                table: "SharedFiles",
                columns: new[] { "OrganizationID", "Timestamp" });

            migrationBuilder.CreateIndex(
                name: "IX_DevicePatches_DeviceID_IsInstalled",
                table: "DevicePatches",
                columns: new[] { "DeviceID", "IsInstalled" });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceSoftware_DeviceID",
                table: "DeviceSoftware",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookDeliveries_OrganizationID",
                table: "WebhookDeliveries",
                column: "OrganizationID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeviceSoftware");

            migrationBuilder.DropTable(
                name: "WebhookDeliveries");

            migrationBuilder.DropIndex(
                name: "IX_SharedFiles_OrganizationID_Timestamp",
                table: "SharedFiles");

            migrationBuilder.DropIndex(
                name: "IX_DevicePatches_DeviceID_IsInstalled",
                table: "DevicePatches");

            migrationBuilder.CreateIndex(
                name: "IX_SharedFiles_OrganizationID",
                table: "SharedFiles",
                column: "OrganizationID");
        }
    }
}
