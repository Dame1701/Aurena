using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Playlist.Plugin.Migrations
{
    /// <inheritdoc />
    public partial class AddYearToPlaylist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<uint>(
                name: "Year",
                table: "Pls_Playlist",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Year",
                table: "Pls_Playlist");
        }
    }
}
