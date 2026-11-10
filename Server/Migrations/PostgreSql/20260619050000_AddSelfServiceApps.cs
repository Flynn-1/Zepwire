using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Zepwire.Server.Data;

namespace Zepwire.Server.Migrations.PostgreSql;

[DbContext(typeof(PostgreSqlDbContext))]
[Migration("20260619050000_AddSelfServiceApps")]
public partial class AddSelfServiceApps : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SelfServiceApps",
            columns: table => new
            {
                ID = table.Column<string>(maxLength: 100, nullable: false),
                Name = table.Column<string>(maxLength: 100, nullable: false),
                Description = table.Column<string>(maxLength: 500, nullable: false),
                DownloadUrl = table.Column<string>(maxLength: 1000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SelfServiceApps", x => x.ID);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SelfServiceApps");
    }
}
