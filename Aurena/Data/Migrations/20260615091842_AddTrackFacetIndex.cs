using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackFacetIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Aur_TrackGenre",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Genre = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aur_TrackGenre", x => new { x.SourceId, x.TrackId, x.Genre });
                });

            migrationBuilder.CreateTable(
                name: "Aur_TrackIndex",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    AlbumName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistName = table.Column<string>(type: "TEXT", nullable: false),
                    DurationTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    DateAddedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TrackType = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aur_TrackIndex", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateTable(
                name: "Aur_TrackPlayHistory",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastPlayedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aur_TrackPlayHistory", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackGenre_Genre",
                table: "Aur_TrackGenre",
                column: "Genre");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_AlbumName",
                table: "Aur_TrackIndex",
                column: "AlbumName");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_ArtistName",
                table: "Aur_TrackIndex",
                column: "ArtistName");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_DateAddedUtc",
                table: "Aur_TrackIndex",
                column: "DateAddedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_Name",
                table: "Aur_TrackIndex",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackIndex_TrackType",
                table: "Aur_TrackIndex",
                column: "TrackType");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackPlayHistory_LastPlayedUtc",
                table: "Aur_TrackPlayHistory",
                column: "LastPlayedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Aur_TrackPlayHistory_PlayCount",
                table: "Aur_TrackPlayHistory",
                column: "PlayCount");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aur_TrackGenre");

            migrationBuilder.DropTable(
                name: "Aur_TrackIndex");

            migrationBuilder.DropTable(
                name: "Aur_TrackPlayHistory");
        }
    }
}
