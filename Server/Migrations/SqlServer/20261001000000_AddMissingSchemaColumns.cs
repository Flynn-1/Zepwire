using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    /// <inheritdoc />
    [DbContext(typeof(SqlServerDbContext))]
    [Migration("20261001000000_AddMissingSchemaColumns")]
    public partial class AddMissingSchemaColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ── ZepwireUsers new columns ──────────────────────────────────────────
            migrationBuilder.AddColumn<bool>(
                name: "IsRootServerAdmin",
                table: "ZepwireUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsServerAdminApproved",
                table: "ZepwireUsers",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "MustChangePasswordOnLogin",
                table: "ZepwireUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TempPasswordExpiresAt",
                table: "ZepwireUsers",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasAttemptedFirstLogin",
                table: "ZepwireUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FirstLoginAttemptedAt",
                table: "ZepwireUsers",
                type: "datetimeoffset",
                nullable: true);

            // ── Organizations new columns ─────────────────────────────────────────
            migrationBuilder.AddColumn<bool>(
                name: "IsMspAccount",
                table: "Organizations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ParentOrganizationId",
                table: "Organizations",
                type: "nvarchar(max)",
                nullable: true);

            // ── DevicePatches new columns ─────────────────────────────────────────
            migrationBuilder.AddColumn<string>(
                name: "CurrentVersion",
                table: "DevicePatches",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AvailableVersion",
                table: "DevicePatches",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "DevicePatches",
                type: "nvarchar(max)",
                nullable: true,
                defaultValue: "Available");

            migrationBuilder.AddColumn<string>(
                name: "PatchType",
                table: "DevicePatches",
                type: "nvarchar(max)",
                nullable: true,
                defaultValue: "OS");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedOn",
                table: "DevicePatches",
                type: "datetimeoffset",
                nullable: true);

            // ── QueuedCommands ────────────────────────────────────────────────────
            migrationBuilder.CreateTable(
                name: "QueuedCommands",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    DeviceId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OrganizationId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Shell = table.Column<int>(type: "int", nullable: false),
                    Command = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RunAsSystem = table.Column<bool>(type: "bit", nullable: false),
                    SenderUsername = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SenderConnectionId = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsExecuted = table.Column<bool>(type: "bit", nullable: false),
                    ExecutedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QueuedCommands", x => x.Id);
                });

            // ── DeviceSecurityPostures ────────────────────────────────────────────
            migrationBuilder.CreateTable(
                name: "DeviceSecurityPostures",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    DeviceID = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Score = table.Column<int>(type: "int", nullable: false),
                    PostureJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BitLockerKeysJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    LastSynced = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceSecurityPostures", x => x.ID);
                    table.ForeignKey(
                        name: "FK_DeviceSecurityPostures_Devices_DeviceID",
                        column: x => x.DeviceID,
                        principalTable: "Devices",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            // ── DeviceNetworkDiagnostics ──────────────────────────────────────────
            migrationBuilder.CreateTable(
                name: "DeviceNetworkDiagnostics",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    DeviceID = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DiagnosticsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    LastSynced = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceNetworkDiagnostics", x => x.ID);
                    table.ForeignKey(
                        name: "FK_DeviceNetworkDiagnostics_Devices_DeviceID",
                        column: x => x.DeviceID,
                        principalTable: "Devices",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceSecurityPostures_DeviceID",
                table: "DeviceSecurityPostures",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceNetworkDiagnostics_DeviceID",
                table: "DeviceNetworkDiagnostics",
                column: "DeviceID");

            migrationBuilder.CreateIndex(
                name: "IX_QueuedCommands_DeviceId",
                table: "QueuedCommands",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_QueuedCommands_OrganizationId_IsExecuted",
                table: "QueuedCommands",
                columns: new[] { "OrganizationId", "IsExecuted" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "QueuedCommands");
            migrationBuilder.DropTable(name: "DeviceSecurityPostures");
            migrationBuilder.DropTable(name: "DeviceNetworkDiagnostics");

            migrationBuilder.DropColumn(name: "IsRootServerAdmin", table: "ZepwireUsers");
            migrationBuilder.DropColumn(name: "IsServerAdminApproved", table: "ZepwireUsers");
            migrationBuilder.DropColumn(name: "MustChangePasswordOnLogin", table: "ZepwireUsers");
            migrationBuilder.DropColumn(name: "TempPasswordExpiresAt", table: "ZepwireUsers");
            migrationBuilder.DropColumn(name: "HasAttemptedFirstLogin", table: "ZepwireUsers");
            migrationBuilder.DropColumn(name: "FirstLoginAttemptedAt", table: "ZepwireUsers");

            migrationBuilder.DropColumn(name: "IsMspAccount", table: "Organizations");
            migrationBuilder.DropColumn(name: "ParentOrganizationId", table: "Organizations");

            migrationBuilder.DropColumn(name: "CurrentVersion", table: "DevicePatches");
            migrationBuilder.DropColumn(name: "AvailableColumn", table: "DevicePatches");
            migrationBuilder.DropColumn(name: "Status", table: "DevicePatches");
            migrationBuilder.DropColumn(name: "PatchType", table: "DevicePatches");
            migrationBuilder.DropColumn(name: "UpdatedOn", table: "DevicePatches");
        }
    }
}
