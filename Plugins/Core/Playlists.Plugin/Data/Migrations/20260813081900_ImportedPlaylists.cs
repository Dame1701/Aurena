using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Playlists.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class ImportedPlaylists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LinkedFilePath",
                table: "Pls_PlaylistTrack",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImportedFromPath",
                table: "Pls_Playlist",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LinkedFilePath",
                table: "Pls_PlaylistTrack");

            migrationBuilder.DropColumn(
                name: "ImportedFromPath",
                table: "Pls_Playlist");
        }
    }
}
