using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    [DbContext(typeof(SqlServerDbContext))]
    [Migration("20261206030000_AddMdmPhase3PartA")]
    public partial class AddMdmPhase3PartA : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "SipEnabled", table: "MdmDevices", type: "bit", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "IsSupervised", table: "MdmDevices", type: "bit", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "ActivationLockManageable", table: "MdmDevices", type: "bit", nullable: true);
            migrationBuilder.AddColumn<double>(name: "AvailableDeviceCapacityGb", table: "MdmDevices", type: "float", nullable: true);
            migrationBuilder.AddColumn<double>(name: "TotalDeviceCapacityGb", table: "MdmDevices", type: "float", nullable: true);

            migrationBuilder.CreateTable(
                name: "MdmPolicyTemplates",
                columns: table => new
                {
                    ID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    PolicyType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AutoApplyOnEnroll = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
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
