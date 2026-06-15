using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackIndexArtistId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ArtistId",
                table: "Aur_TrackIndex",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_ArtistId",
                table: "Aur_TrackIndex",
                column: "ArtistId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Aur_TrackIndex_ArtistId",
                table: "Aur_TrackIndex");

            migrationBuilder.DropColumn(
                name: "ArtistId",
                table: "Aur_TrackIndex");
        }
    }
}
