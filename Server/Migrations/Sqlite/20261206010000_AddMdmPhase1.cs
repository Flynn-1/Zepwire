using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    [DbContext(typeof(SqliteDbContext))]
    [Migration("20261206010000_AddMdmPhase1")]
    public partial class AddMdmPhase1 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MdmConfigs",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    PushCertP12Base64 = table.Column<string>(type: "TEXT", nullable: true),
                    PushCertPassword = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    PushTopic = table.Column<string>(type: "TEXT", maxLength: 255, nullable: true),
                    PushCertSubject = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    PushCertExpiresAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    IdentityCaP12Base64 = table.Column<string>(type: "TEXT", nullable: true),
                    IdentityCaPassword = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_MdmConfigs", x => x.ID));

            migrationBuilder.CreateTable(
                name: "MdmDevices",
                columns: table => new
                {
                    UDID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    SerialNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    DeviceName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    ModelName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Model = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    OSVersion = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    BuildVersion = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    PushMagic = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    DeviceTokenBase64 = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    UnlockTokenBase64 = table.Column<string>(type: "TEXT", nullable: true),
                    FileVaultEnabled = table.Column<bool>(type: "INTEGER", nullable: false, defaultValue: false),
                    FileVaultRecoveryKey = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, defaultValue: "Enrolled"),
                    EnrolledAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    LastCheckIn = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_MdmDevices", x => x.UDID));

            migrationBuilder.CreateTable(
                name: "MdmCommands",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    MdmDeviceUDID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    OrganizationID = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    RequestType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    DisplayLabel = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    PayloadXml = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false, defaultValue: "Pending"),
                    ErrorMessage = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_MdmCommands", x => x.ID));
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("MdmCommands");
            migrationBuilder.DropTable("MdmDevices");
            migrationBuilder.DropTable("MdmConfigs");
        }
    }
}
