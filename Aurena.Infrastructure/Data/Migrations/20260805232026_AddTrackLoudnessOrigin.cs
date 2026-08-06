using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackLoudnessOrigin : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows predate provenance tracking, so their origin is unknown: LoudnessOrigin.None (0),
            // the lowest authority. A tag scan may therefore refresh them, and the first deep sweep after this
            // migration re-measures them (none are yet marked DeepAnalysis) and stamps the real origin — after
            // which subsequent sweeps skip them. New rows always set Origin explicitly.
            migrationBuilder.AddColumn<int>(
                name: "Origin",
                table: "Aud_TrackLoudness",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Origin",
                table: "Aud_TrackLoudness");
        }
    }
}
