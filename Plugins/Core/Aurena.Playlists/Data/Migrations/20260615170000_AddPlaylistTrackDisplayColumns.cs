using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Playlists.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaylistTrackDisplayColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Pls_PlaylistTrack",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ArtistName",
                table: "Pls_PlaylistTrack",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "AlbumName",
                table: "Pls_PlaylistTrack",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "DurationTicks",
                table: "Pls_PlaylistTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "TrackNumber",
                table: "Pls_PlaylistTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Name", table: "Pls_PlaylistTrack");
            migrationBuilder.DropColumn(name: "ArtistName", table: "Pls_PlaylistTrack");
            migrationBuilder.DropColumn(name: "AlbumName", table: "Pls_PlaylistTrack");
            migrationBuilder.DropColumn(name: "DurationTicks", table: "Pls_PlaylistTrack");
            migrationBuilder.DropColumn(name: "TrackNumber", table: "Pls_PlaylistTrack");
        }
    }
}
