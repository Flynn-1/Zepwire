using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

namespace Zepwire.Server.Migrations.PostgreSql;

[DbContext(typeof(PostgreSqlDbContext))]
[Migration("20260619000000_AddDeviceModelAndSerial")]
public partial class AddDeviceModelAndSerial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DeviceModel",
            table: "Devices",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "SerialNumber",
            table: "Devices",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "DeviceModel",
            table: "Devices");

        migrationBuilder.DropColumn(
            name: "SerialNumber",
            table: "Devices");
    }
}
