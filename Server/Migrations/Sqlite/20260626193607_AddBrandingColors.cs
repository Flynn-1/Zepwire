using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddBrandingColors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SHA256Hash",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Manufacturer",
                table: "Devices",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrimaryColor",
                table: "BrandingInfos",
                type: "TEXT",
                maxLength: 7,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SecondaryColor",
                table: "BrandingInfos",
                type: "TEXT",
                maxLength: 7,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SHA256Hash",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "Manufacturer",
                table: "Devices");

            migrationBuilder.DropColumn(
                name: "PrimaryColor",
                table: "BrandingInfos");

            migrationBuilder.DropColumn(
                name: "SecondaryColor",
                table: "BrandingInfos");
        }
    }
}
