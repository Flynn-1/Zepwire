using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddHardwareTelemetryFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ActiveServices",
                table: "Devices",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "AntivirusProduct",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosReleaseDate",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BiosVersion",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayAdapters",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DomainName",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FirewallStatus",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Motherboard",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NetVersion",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcessorName",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsDisplayVersion",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsInstallationType",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WindowsVersion",
                table: "Devices",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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
        }
    }
}
