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
    [Migration("20261001010000_AddApiTokenScopeAndExpiry")]
    public partial class AddApiTokenScopeAndExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ME-8: Add Scope (flags enum stored as INTEGER) and ExpiresAt to ApiTokens.
            // Default Scope = -1 (all bits set = FullAccess) preserves backwards compat.
            migrationBuilder.AddColumn<int>(
                name: "Scope",
                table: "ApiTokens",
                type: "INTEGER",
                nullable: false,
                defaultValue: -1);  // -1 = ~0 = ApiTokenScope.FullAccess

            migrationBuilder.AddColumn<string>(
                name: "ExpiresAt",
                table: "ApiTokens",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Scope", table: "ApiTokens");
            migrationBuilder.DropColumn(name: "ExpiresAt", table: "ApiTokens");
        }
    }
}
