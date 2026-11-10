using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class NormalizeAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.CreateTable(
                name: "AlertRecipients",
                columns: table => new
                {
                    ID = table.Column<string>(type: "TEXT", nullable: false),
                    AlertID = table.Column<string>(type: "TEXT", nullable: false),
                    UserID = table.Column<string>(type: "TEXT", nullable: false),
                    IsRead = table.Column<bool>(type: "INTEGER", nullable: false),
                    ZepwireUserId = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertRecipients", x => x.ID);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_Alerts_AlertID",
                        column: x => x.AlertID,
                        principalTable: "Alerts",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_ZepwireUsers_UserID",
                        column: x => x.UserID,
                        principalTable: "ZepwireUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertRecipients_ZepwireUsers_ZepwireUserId",
                        column: x => x.ZepwireUserId,
                        principalTable: "ZepwireUsers",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_AlertID",
                table: "AlertRecipients",
                column: "AlertID");

            migrationBuilder.Sql(
                "INSERT INTO AlertRecipients (ID, AlertID, UserID, IsRead) " +
                "SELECT lower(hex(randomblob(16))), ID, UserID, 0 " +
                "FROM Alerts WHERE UserID IS NOT NULL AND UserID != '';");

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_UserID",
                table: "AlertRecipients",
                column: "UserID");

            migrationBuilder.CreateIndex(
                name: "IX_AlertRecipients_ZepwireUserId",
                table: "AlertRecipients",
                column: "ZepwireUserId");

            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_ZepwireUsers_UserID",
                table: "Alerts");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_UserID",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "UserID",
                table: "Alerts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AlertRecipients");

            migrationBuilder.AddColumn<string>(
                name: "UserID",
                table: "Alerts",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_UserID",
                table: "Alerts",
                column: "UserID");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_ZepwireUsers_UserID",
                table: "Alerts",
                column: "UserID",
                principalTable: "ZepwireUsers",
                principalColumn: "Id");
        }
    }
}
