using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.PostgreSql
{
    [DbContext(typeof(PostgreSqlDbContext))]
    [Migration("20261206030000_AddMdmPhase3PartA")]
    public partial class AddMdmPhase3PartA : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "SipEnabled", table: "MdmDevices", type: "boolean", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "IsSupervised", table: "MdmDevices", type: "boolean", nullable: true);
            migrationBuilder.AddColumn<bool>(name: "ActivationLockManageable", table: "MdmDevices", type: "boolean", nullable: true);
            migrationBuilder.AddColumn<double>(name: "AvailableDeviceCapacityGb", table: "MdmDevices", type: "double precision", nullable: true);
            migrationBuilder.AddColumn<double>(name: "TotalDeviceCapacityGb", table: "MdmDevices", type: "double precision", nullable: true);

            migrationBuilder.CreateTable(
                name: "MdmPolicyTemplates",
                columns: table => new
                {
                    ID = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    PolicyType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    AutoApplyOnEnroll = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
