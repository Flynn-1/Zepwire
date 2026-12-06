using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    [DbContext(typeof(SqlServerDbContext))]
    [Migration("20261206020000_AddMdmPhase2")]
    public partial class AddMdmPhase2 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoPushPppcOnEnroll",
                table: "MdmConfigs",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "InstalledProfilesJson",
                table: "MdmDevices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AvailableUpdatesJson",
                table: "MdmDevices",
                type: "nvarchar(max)",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AutoPushPppcOnEnroll", table: "MdmConfigs");
            migrationBuilder.DropColumn(name: "InstalledProfilesJson", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "AvailableUpdatesJson", table: "MdmDevices");
        }
    }
}
