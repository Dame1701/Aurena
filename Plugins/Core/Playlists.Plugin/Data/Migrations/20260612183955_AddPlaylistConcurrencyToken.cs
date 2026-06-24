using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Playlists.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlaylistConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "Pls_Playlist",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Pls_Playlist");
        }
    }
}
