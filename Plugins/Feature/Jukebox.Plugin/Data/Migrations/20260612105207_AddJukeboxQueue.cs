using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jukebox.Plugin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddJukeboxQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Jkb_QueueEntry",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    Username = table.Column<string>(type: "TEXT", nullable: false),
                    CollectionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    TrackIndex = table.Column<int>(type: "INTEGER", nullable: false),
                    TrackTitle = table.Column<string>(type: "TEXT", nullable: false),
                    Artist = table.Column<string>(type: "TEXT", nullable: true),
                    CollectionName = table.Column<string>(type: "TEXT", nullable: true),
                    DurationSeconds = table.Column<double>(type: "REAL", nullable: true),
                    AddedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Jkb_QueueEntry", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Jkb_QueueEntry_Position",
                table: "Jkb_QueueEntry",
                column: "Position");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Jkb_QueueEntry");
        }
    }
}
