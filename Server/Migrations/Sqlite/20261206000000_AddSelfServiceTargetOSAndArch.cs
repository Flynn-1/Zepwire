using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    [DbContext(typeof(SqliteDbContext))]
    [Migration("20261206000000_AddSelfServiceTargetOSAndArch")]
    public partial class AddSelfServiceTargetOSAndArch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TargetOS",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 50,
                nullable: true,
                defaultValue: "All");

            migrationBuilder.AddColumn<string>(
                name: "TargetArchitecture",
                table: "SelfServiceApps",
                type: "TEXT",
                maxLength: 50,
                nullable: true,
                defaultValue: "All");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "TargetOS", table: "SelfServiceApps");
            migrationBuilder.DropColumn(name: "TargetArchitecture", table: "SelfServiceApps");
        }
    }
}
