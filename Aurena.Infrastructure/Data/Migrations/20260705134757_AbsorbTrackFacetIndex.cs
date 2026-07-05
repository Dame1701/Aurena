using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AbsorbTrackFacetIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Idx_TrackFacet",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    AlbumName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DurationTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    DateAddedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TrackType = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Idx_TrackFacet", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateTable(
                name: "Idx_TrackGenre",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Genre = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Idx_TrackGenre", x => new { x.SourceId, x.TrackId, x.Genre });
                });

            migrationBuilder.CreateTable(
                name: "Idx_TrackPlayHistory",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayCount = table.Column<int>(type: "INTEGER", nullable: false),
                    LastPlayedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Idx_TrackPlayHistory", x => new { x.SourceId, x.TrackId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackFacet_AlbumName",
                table: "Idx_TrackFacet",
                column: "AlbumName");

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackFacet_ArtistName",
                table: "Idx_TrackFacet",
                column: "ArtistName");

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackFacet_DateAddedUtc",
                table: "Idx_TrackFacet",
                column: "DateAddedUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackFacet_Name",
                table: "Idx_TrackFacet",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackFacet_TrackType",
                table: "Idx_TrackFacet",
                column: "TrackType");

            migrationBuilder.CreateIndex(
                name: "IX_Idx_TrackGenre_Genre",
                table: "Idx_TrackGenre",
                column: "Genre");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Idx_TrackFacet");

            migrationBuilder.DropTable(
                name: "Idx_TrackGenre");

            migrationBuilder.DropTable(
                name: "Idx_TrackPlayHistory");
        }
    }
}
