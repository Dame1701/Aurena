using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Playlists.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropPlaylistArtistYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Artist",
                table: "Pls_Playlist");

            migrationBuilder.DropColumn(
                name: "Year",
                table: "Pls_Playlist");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Artist",
                table: "Pls_Playlist",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<uint>(
                name: "Year",
                table: "Pls_Playlist",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0u);
        }
    }
}
