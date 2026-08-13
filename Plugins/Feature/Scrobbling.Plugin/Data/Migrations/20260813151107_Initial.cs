using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scrobbling.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Scb_PendingListen",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TrackName = table.Column<string>(type: "TEXT", nullable: false),
                    ArtistName = table.Column<string>(type: "TEXT", nullable: false),
                    ReleaseName = table.Column<string>(type: "TEXT", nullable: true),
                    DurationTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    ListenedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    AttemptCount = table.Column<int>(type: "INTEGER", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Scb_PendingListen", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Scb_PendingListen_NextAttemptUtc",
                table: "Scb_PendingListen",
                column: "NextAttemptUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Scb_PendingListen");
        }
    }
}
