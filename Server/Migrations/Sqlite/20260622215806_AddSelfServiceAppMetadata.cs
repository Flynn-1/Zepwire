using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddSelfServiceAppMetadata : Migration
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
                type: "TEXT",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetGroupId",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallArguments",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UninstallPath",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "OrganizationID",
                table: "SavedScripts",
                type: "TEXT",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "TEXT");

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

            migrationBuilder.DropColumn(
                name: "Category",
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

            migrationBuilder.AlterColumn<string>(
                name: "OrganizationID",
                table: "SavedScripts",
                type: "TEXT",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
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
