using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Playlists.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class MoveSmartPlaylistIndexToPlaylists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Pls_TrackGenre",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Genre = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pls_TrackGenre", x => new { x.SourceId, x.TrackId, x.Genre });
                });

            migrationBuilder.CreateTable(
                name: "Pls_TrackIndex",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    AlbumName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DurationTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    DateAddedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TrackType = table.Column<int>(type: "INTEGER", nullable: false),
                    Rating = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pls_TrackIndex", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateTable(
                name: "Pls_TrackPlayHistory",
                columns: table => new
                {
                    SourceId = table.Column<string>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastPlayedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Pls_TrackPlayHistory", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackGenre_Genre",
                table: "Pls_TrackGenre",
                column: "Genre");

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackIndex_AlbumName",
                table: "Pls_TrackIndex",
                column: "AlbumName");

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackIndex_ArtistName",
                table: "Pls_TrackIndex",
                column: "ArtistName");

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackIndex_DateAddedUtc",
                table: "Pls_TrackIndex",
                column: "DateAddedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackIndex_Name",
                table: "Pls_TrackIndex",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Pls_TrackIndex_TrackType",
                table: "Pls_TrackIndex",
                column: "TrackType");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Pls_TrackGenre");

            migrationBuilder.DropTable(
                name: "Pls_TrackIndex");

            migrationBuilder.DropTable(
                name: "Pls_TrackPlayHistory");
        }
    }
}
