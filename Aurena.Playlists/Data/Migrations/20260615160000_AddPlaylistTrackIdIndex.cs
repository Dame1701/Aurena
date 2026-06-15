using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Playlists.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaylistTrackIdIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Pls_PlaylistTrack_TrackId",
                table: "Pls_PlaylistTrack",
                column: "TrackId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Pls_PlaylistTrack_TrackId",
                table: "Pls_PlaylistTrack");
        }
    }
}
