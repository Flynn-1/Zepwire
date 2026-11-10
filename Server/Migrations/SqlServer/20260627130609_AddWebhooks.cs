using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class AddWebhooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SavedScripts_Organizations_OrganizationID",
                table: "SavedScripts");

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "SelfServiceApps",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SHA256Hash",
                table: "SelfServiceApps",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetGroupId",
                table: "SelfServiceApps",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallArguments",
                table: "SelfServiceApps",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallPath",
                table: "SelfServiceApps",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Version",
                table: "SelfServiceApps",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "OrganizationID",
                table: "SavedScripts",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddColumn<int>(
                name: "ActiveServices",
                table: "Devices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AntivirusProduct",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosReleaseDate",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosVersion",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayAdapters",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DomainName",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirewallStatus",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Manufacturer",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motherboard",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NetVersion",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcessorName",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsDisplayVersion",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsInstallationType",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsVersion",
                table: "Devices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrimaryColor",
                table: "BrandingInfos",
                type: "nvarchar(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SecondaryColor",
                table: "BrandingInfos",
                type: "nvarchar(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "WebhookEndpoints",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    CreatedOn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SecretToken = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    OrganizationID = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebhookEndpoints", x => x.ID);
                    table.ForeignKey(
                        name: "FK_WebhookEndpoints_Organizations_OrganizationID",
                        column: x => x.OrganizationID,
                        principalTable: "Organizations",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEndpoints_OrganizationID",
                table: "WebhookEndpoints",
                column: "OrganizationID");

            migrationBuilder.AddForeignKey(
                name: "FK_SavedScripts_Organizations_OrganizationID",
                table: "SavedScripts",
                column: "OrganizationID",
                principalTable: "Organizations",
                principalColumn: "ID");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SavedScripts_Organizations_OrganizationID",
                table: "SavedScripts");

            migrationBuilder.DropTable(
                name: "WebhookEndpoints");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "SHA256Hash",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "TargetGroupId",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "UninstallArguments",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "UninstallPath",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "ActiveServices",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "AntivirusProduct",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "BiosReleaseDate",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "BiosVersion",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "DisplayAdapters",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "DomainName",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "FirewallStatus",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Manufacturer",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "Motherboard",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "NetVersion",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "ProcessorName",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "WindowsDisplayVersion",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "WindowsInstallationType",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "WindowsVersion",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "PrimaryColor",
                table: "BrandingInfos");

            migrationBuilder.DropColumn(
                name: "SecondaryColor",
                table: "BrandingInfos");

            migrationBuilder.AlterColumn<string>(
                name: "OrganizationID",
                table: "SavedScripts",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_SavedScripts_Organizations_OrganizationID",
                table: "SavedScripts",
                column: "OrganizationID",
                principalTable: "Organizations",
                principalColumn: "ID",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
