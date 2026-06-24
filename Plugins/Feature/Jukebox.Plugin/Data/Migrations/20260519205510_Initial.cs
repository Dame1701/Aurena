using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jukebox.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Jkb_User",
                columns: table => new
                {
                    Id = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Email = table.Column<string>(type: "TEXT", nullable: true),
                    Token = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jkb_User", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Jkb_User_Email",
                table: "Jkb_User",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Jkb_User_Token",
                table: "Jkb_User",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Jkb_User");
        }
    }
}
