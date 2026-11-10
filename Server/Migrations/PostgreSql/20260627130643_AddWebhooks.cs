using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.PostgreSql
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
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SHA256Hash",
                table: "SelfServiceApps",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetGroupId",
                table: "SelfServiceApps",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallArguments",
                table: "SelfServiceApps",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallPath",
                table: "SelfServiceApps",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Version",
                table: "SelfServiceApps",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "OrganizationID",
                table: "SavedScripts",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<int>(
                name: "ActiveServices",
                table: "Devices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AntivirusProduct",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosReleaseDate",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosVersion",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayAdapters",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DomainName",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirewallStatus",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Manufacturer",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motherboard",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NetVersion",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcessorName",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsDisplayVersion",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsInstallationType",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsVersion",
                table: "Devices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrimaryColor",
                table: "BrandingInfos",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SecondaryColor",
                table: "BrandingInfos",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "WebhookEndpoints",
                columns: table => new
                {
                    ID = table.Column<string>(type: "text", nullable: false),
                    CreatedOn = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SecretToken = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    OrganizationID = table.Column<string>(type: "text", nullable: false)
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
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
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
