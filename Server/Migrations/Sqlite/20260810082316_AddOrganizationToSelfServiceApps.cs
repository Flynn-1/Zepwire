using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddOrganizationToSelfServiceApps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<byte[]>(
                name: "FileContents",
                table: "SharedFiles",
                type: "BLOB",
                nullable: true,
                oldClrType: typeof(byte[]),
                oldType: "BLOB");

            migrationBuilder.AddColumn<string>(
                name: "OrganizationID",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SelfServiceApps_OrganizationID",
                table: "SelfServiceApps",
                column: "OrganizationID");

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

            migrationBuilder.DropIndex(
                name: "IX_SelfServiceApps_OrganizationID",
                table: "SelfServiceApps");

            migrationBuilder.DropColumn(
                name: "OrganizationID",
                table: "SelfServiceApps");

            migrationBuilder.AlterColumn<byte[]>(
                name: "FileContents",
                table: "SharedFiles",
                type: "BLOB",
                nullable: false,
                defaultValue: new byte[0],
                oldClrType: typeof(byte[]),
                oldType: "BLOB",
                oldNullable: true);
        }
    }
}
