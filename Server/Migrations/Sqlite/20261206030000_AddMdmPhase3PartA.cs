using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    [DbContext(typeof(SqliteDbContext))]
    [Migration("20261206030000_AddMdmPhase3PartA")]
    public partial class AddMdmPhase3PartA : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "SipEnabled", table: "MdmDevices", type: "INTEGER", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "IsSupervised", table: "MdmDevices", type: "INTEGER", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "ActivationLockManageable", table: "MdmDevices", type: "INTEGER", nullable: true);
            migrationBuilder.AddColumn<double>(name: "AvailableDeviceCapacityGb", table: "MdmDevices", type: "REAL", nullable: true);
            migrationBuilder.AddColumn<double>(name: "TotalDeviceCapacityGb", table: "MdmDevices", type: "REAL", nullable: true);

            migrationBuilder.CreateTable(
                name: "MdmPolicyTemplates",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    PolicyType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    PayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    AutoApplyOnEnroll = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MdmPolicyTemplates", x => x.ID);
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "MdmPolicyTemplates");
            migrationBuilder.DropColumn(name: "SipEnabled", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "IsSupervised", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "ActivationLockManageable", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "AvailableDeviceCapacityGb", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "TotalDeviceCapacityGb", table: "MdmDevices");
        }
    }
}
