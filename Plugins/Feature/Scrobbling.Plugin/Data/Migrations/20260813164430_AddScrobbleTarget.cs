using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scrobbling.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddScrobbleTarget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Scb_PendingListen_NextAttemptUtc",
                table: "Scb_PendingListen");

            // Existing rows predate multi-target and were all ListenBrainz-bound, so default them there
            // rather than to "" (which would orphan a listen queued before this migration).
            migrationBuilder.AddColumn<string>(
                name: "Target",
                table: "Scb_PendingListen",
                type: "TEXT",
                nullable: false,
                defaultValue: "listenbrainz");

            migrationBuilder.CreateIndex(
                name: "IX_Scb_PendingListen_Target_NextAttemptUtc",
                table: "Scb_PendingListen",
                columns: new[] { "Target", "NextAttemptUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Scb_PendingListen_Target_NextAttemptUtc",
                table: "Scb_PendingListen");

            migrationBuilder.DropColumn(
                name: "Target",
                table: "Scb_PendingListen");

            migrationBuilder.CreateIndex(
                name: "IX_Scb_PendingListen_NextAttemptUtc",
                table: "Scb_PendingListen",
                column: "NextAttemptUtc");
        }
    }
}
