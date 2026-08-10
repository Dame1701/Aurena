using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Albums.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAlbumTrackFileSignature : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FileModifiedTicks",
                table: "Alb_AlbumTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "FileSizeBytes",
                table: "Alb_AlbumTrack",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FileModifiedTicks",
                table: "Alb_AlbumTrack");

            migrationBuilder.DropColumn(
                name: "FileSizeBytes",
                table: "Alb_AlbumTrack");
        }
    }
}
