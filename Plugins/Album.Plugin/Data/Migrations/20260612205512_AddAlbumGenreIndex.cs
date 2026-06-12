using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Album.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAlbumGenreIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Alb_AlbumGenre",
                columns: table => new
                {
                    AlbumId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Alb_AlbumGenre", x => new { x.AlbumId, x.Name });
                    table.ForeignKey(
                        name: "FK_Alb_AlbumGenre_Alb_Album_AlbumId",
                        column: x => x.AlbumId,
                        principalTable: "Alb_Album",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Alb_AlbumGenre_Name",
                table: "Alb_AlbumGenre",
                column: "Name");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Alb_AlbumGenre");
        }
    }
}
