using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aurena.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTrackLoudnessStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing rows all carry valid gain values (tag-derived measurements), so they are Analysed
            // (LoudnessState.Analysed = 1) — not the enum's 0 default, which is the never-persisted
            // Unanalysed. New rows always set Status explicitly.
            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "Aud_TrackLoudness",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Status",
                table: "Aud_TrackLoudness");
        }
    }
}
