using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackLoudness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Aud_TrackLoudness",
                columns: table => new
                {
                    SourceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackGainDb = table.Column<double>(type: "REAL", nullable: false),
                    AlbumGainDb = table.Column<double>(type: "REAL", nullable: false),
                    TrackPeak = table.Column<double>(type: "REAL", nullable: false),
                    AlbumPeak = table.Column<double>(type: "REAL", nullable: false),
                    IntegratedLufs = table.Column<double>(type: "REAL", nullable: false),
                    ReferenceLufs = table.Column<double>(type: "REAL", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aud_TrackLoudness", x => new { x.SourceId, x.TrackId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aud_TrackLoudness");
        }
    }
}
