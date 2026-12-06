using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.SqlServer
{
    [DbContext(typeof(SqlServerDbContext))]
    [Migration("20261206050000_AddMdmPhase4")]
    public partial class AddMdmPhase4 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "InstalledAppsJson", table: "MdmDevices", type: "nvarchar(max)", nullable: true);
            migrationBuilder.AddColumn<string>(name: "InstalledCertsJson", table: "MdmDevices", type: "nvarchar(max)", nullable: true);
            migrationBuilder.AddColumn<string>(name: "ActivationLockBypassCode", table: "MdmDevices", type: "nvarchar(200)", maxLength: 200, nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "InstalledAppsJson", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "InstalledCertsJson", table: "MdmDevices");
            migrationBuilder.DropColumn(name: "ActivationLockBypassCode", table: "MdmDevices");
        }
    }
}
