using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Playlists.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSmartPlaylistDefinition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefinitionJson",
                table: "Pls_Playlist",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefinitionJson",
                table: "Pls_Playlist");
        }
    }
}
