using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jukebox.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddJukeboxQueueArtworkPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArtworkPath",
                table: "Jkb_QueueEntry",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ArtworkPath",
                table: "Jkb_QueueEntry");
        }
    }
}
