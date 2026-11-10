using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_ZepwireUsers_UserID",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_ScriptRuns_OrganizationID",
                table: "ScriptRuns");

            migrationBuilder.DropIndex(
                name: "IX_ScriptResults_DeviceID",
                table: "ScriptResults");

            migrationBuilder.DropIndex(
                name: "IX_DevicePatches_DeviceID",
                table: "DevicePatches");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_UserID",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "UserID",
                table: "Alerts");

            migrationBuilder.AlterColumn<byte[]>(
                name: "FileContents",
                table: "SharedFiles",
                type: "bytea",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "bytea");

            migrationBuilder.AddColumn<string>(
                name: "OrganizationID",
                table: "SelfServiceApps",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "RemediationPolicies",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetOs",
                table: "RemediationPolicies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AlertRecipients",
                columns: table => new
                {
                    ID = table.Column<string>(type: "text", nullable: false),
                    AlertID = table.Column<string>(type: "text", nullable: false),
                    UserID = table.Column<string>(type: "text", nullable: false),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    ZepwireUserId = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertRecipients", x => x.ID);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_Alerts_AlertID",
                        column: x => x.AlertID,
                        principalTable: "Alerts",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_ZepwireUsers_UserID",
                        column: x => x.UserID,
                        principalTable: "ZepwireUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_ZepwireUsers_ZepwireUserId",
                        column: x => x.ZepwireUserId,
                        principalTable: "ZepwireUsers",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SharedFiles_Timestamp",
                table: "SharedFiles",
                column: "Timestamp");

            migrationBuilder.CreateIndex(
                name: "IX_SelfServiceApps_OrganizationID",
                table: "SelfServiceApps",
                column: "OrganizationID");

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

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_AlertID",
                table: "AlertRecipients",
                column: "AlertID");

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_UserID",
                table: "AlertRecipients",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_ZepwireUserId",
                table: "AlertRecipients",
                column: "ZepwireUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_SelfServiceApps_Organizations_OrganizationID",
                table: "SelfServiceApps",
                column: "OrganizationID",
                principalTable: "Organizations",
                principalColumn: "ID",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SelfServiceApps_Organizations_OrganizationID",
                table: "SelfServiceApps");

            migrationBuilder.DropTable(
                name: "AlertRecipients");

            migrationBuilder.DropIndex(
                name: "IX_SharedFiles_Timestamp",
                table: "SharedFiles");

            migrationBuilder.DropIndex(
                name: "IX_SelfServiceApps_OrganizationID",
                table: "SelfServiceApps");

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

            migrationBuilder.DropColumn(
                name: "OrganizationID",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "RemediationPolicies");

            migrationBuilder.DropColumn(
                name: "TargetOs",
                table: "RemediationPolicies");

            migrationBuilder.AlterColumn<byte[]>(
                name: "FileContents",
                table: "SharedFiles",
                type: "bytea",
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserID",
                table: "Alerts",
                type: "text",
                nullable: false,
                defaultValue: "");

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

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_UserID",
                table: "Alerts",
                column: "UserID");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_ZepwireUsers_UserID",
                table: "Alerts",
                column: "UserID",
                principalTable: "ZepwireUsers",
                principalColumn: "Id");
        }
    }
}
