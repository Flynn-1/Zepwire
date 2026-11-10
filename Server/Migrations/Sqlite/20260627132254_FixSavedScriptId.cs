using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zepwire.Server.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class FixSavedScriptId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RemediationPolicies_SavedScripts_SavedScriptId1",
                table: "RemediationPolicies");

            migrationBuilder.DropIndex(
                name: "IX_RemediationPolicies_SavedScriptId1",
                table: "RemediationPolicies");

            migrationBuilder.DropColumn(
                name: "SavedScriptId1",
                table: "RemediationPolicies");

            migrationBuilder.CreateIndex(
                name: "IX_RemediationPolicies_SavedScriptId",
                table: "RemediationPolicies",
                column: "SavedScriptId");

            migrationBuilder.AddForeignKey(
                name: "FK_RemediationPolicies_SavedScripts_SavedScriptId",
                table: "RemediationPolicies",
                column: "SavedScriptId",
                principalTable: "SavedScripts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RemediationPolicies_SavedScripts_SavedScriptId",
                table: "RemediationPolicies");

            migrationBuilder.DropIndex(
                name: "IX_RemediationPolicies_SavedScriptId",
                table: "RemediationPolicies");

            migrationBuilder.AddColumn<Guid>(
                name: "SavedScriptId1",
                table: "RemediationPolicies",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RemediationPolicies_SavedScriptId1",
                table: "RemediationPolicies",
                column: "SavedScriptId1");

            migrationBuilder.AddForeignKey(
                name: "FK_RemediationPolicies_SavedScripts_SavedScriptId1",
                table: "RemediationPolicies",
                column: "SavedScriptId1",
                principalTable: "SavedScripts",
                principalColumn: "Id");
        }
    }
}
